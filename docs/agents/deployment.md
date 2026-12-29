# 部署

本仓库的**部署基线**（见 [GLOSSARY.md](../../GLOSSARY.md) 与 [ADR-0030](../adr/0030-deployment-baseline.md)）采用单节点 Docker Compose 形态：跨端编排位于 `deploy/compose/compose.yaml`，站点取值与密钥由未跟踪的 `deploy/compose/.env` 注入，镜像在所属端构建。本文件同时承载部署规约与生产部署实施步骤：依赖前提、拓扑与端口、入口与证书准备、配置与密钥填写、首次启动与引导管理员、部署验收与定时检查、备份与恢复、升级与回退、排障与日志查看、日志契约与 OTel 兼容。应用配置键的权威清单、语义、默认值与约束见 [backend.md](backend.md#配置)，本文件只写部署侧操作口径，不复制第二份配置清单。

## 依赖前提

- 单机 Linux x86_64，Docker Engine 与 Compose v2（开发机 Docker Desktop 按同构环境对待）。
- 构建镜像与还原依赖需要访问镜像仓库、NuGet 源与 npm 源；运行态不需要外网。
- 宿主机默认回环端口 5432 与入口 HTTPS 端口 443 未被占用；被占用时用 `POSTGRES_PORT`、`WEB_HTTPS_PORT` 调整。
- 部署前准备未跟踪的 `deploy/compose/.env` 与部署方提供的证书、私钥（`deploy/compose/certs/server.crt`、`server.key`）；配置缺失或非法、证书缺失或不可读时启动失败。
- 备份、恢复、升级与回退通过 `docker compose exec` 在 `postgres:17-alpine` 容器内执行 `pg_dump`、`pg_restore`、`psql`，宿主机无需安装 PostgreSQL 客户端；宿主机需有部署运维账号可读写的仓库外备份目录。
- 部署验收冒烟 `pnpm check:deploy` 需要可用的 Docker（Docker Engine 或 Docker Desktop 与 Compose v2）以及 `openssl`。
- 端到端测试 `pnpm check:e2e` 需要与部署验收相同的 Docker 与 `openssl`，以及经 `pnpm --filter @wewant/web exec playwright install chromium` 安装的 Chromium（CI 只安装 Chromium）。

## 拓扑与端口

Compose 栈默认项目名为 `wewant-iot`，包含以下服务，均使用 `restart: unless-stopped`：

- `postgres`：`postgres:17-alpine`，数据持久化到命名卷 `postgres-data`（默认卷名 `wewant-iot_postgres-data`）。健康检查使用 `pg_isready`。
- `api`：由 `backend/Dockerfile` 构建的 `wewant-iot/api` 镜像，仅加入 Compose 内部网络、不发布宿主机端口，容器内监听 8080；启动顺序等待 `postgres` 健康就绪。健康检查同时请求 `http://127.0.0.1:8080/health/live` 与 `http://127.0.0.1:8080/health/ready`。API 只信任入口代理地址（`WEWANT_WEB_IP`）发来的 `X-Forwarded-Proto` 与 `X-Forwarded-Host` 转发头，用于还原入口协议与原始主机名；其他来源的转发头不参与安全判定。
- `web`：由 `web/Dockerfile` 构建的 `wewant-iot/web` 镜像，最终阶段基于非 root 的 Nginx 提供 Web 静态资源，同时作为唯一对外同源 HTTPS 入口：终止 TLS，把 `/api` 与 `/health` 反向代理到 `api:8080`，并在转发时重写 `Host`、`X-Forwarded-Proto` 与 `X-Forwarded-Host`。启动顺序等待 `api` 健康就绪；证书目录只读挂载自 `deploy/compose/certs/`。`web` 不设置容器健康检查，入口可用性经 HTTPS 的 `/health/live` 与 `/health/ready` 验证。

端口默认值与调整：

| 服务 | 默认发布 | 调整方式 |
|------|----------|----------|
| `web` | `0.0.0.0:443`（容器内 8443），唯一对外入口 | `.env` 的 `WEB_HTTPS_PORT` 改宿主机端口 |
| `postgres` | `127.0.0.1:5432`，仅部署机回环可达，供本机工具连接查看 | `.env` 的 `POSTGRES_PORT` 改端口；`POSTGRES_BIND_ADDRESS` 改绑定地址。绑定到非回环地址会把数据库暴露到网络，须按现场网络策略配套防火墙与访问控制 |
| `api` | 不发布宿主机端口，仅在 Compose 网络内以 `api:8080` 访问 | 基线不提供对外发布端口；部署验收或排障在容器内访问 |

内部网络使用 `bridge`，子网与 Web 入口固定地址由部署方在 `.env` 中按现场网络规划填写 `WEWANT_NETWORK_SUBNET` 与 `WEWANT_WEB_IP`（子网与地址由现场分配，仓库不内嵌默认值；Web 地址须落在子网内），API 与 PostgreSQL 地址由 Compose 动态分配；API 的可信代理地址取自 `WEWANT_WEB_IP`。地址冲突或网络策略调整时修改这两项；端口与网段策略按现场网络与防火墙要求调整，不假设固定拓扑。调整端口、绑定地址或网段后，须确认现场防火墙、负载均衡或前置代理同步放行/转发，且入口客户端访问的 HTTPS 端口与证书主机名一致。

### 健康语义

- `/health/live` 不检查依赖，进程存活即返回 200；`/health/ready` 包含平台治理数据库连通性检查，数据库不可连接时返回 503。
- 数据库停止时 API 的 ready 不健康，但 live 与进程本身不受影响。由于 API 容器的健康检查同时请求两条端点，数据库不可用期间容器健康状态为 unhealthy（进程不退出，不触发 `restart`）；数据库恢复后健康状态随之恢复。
- 经 HTTPS 入口访问的 `/health/live` 与 `/health/ready` 还会经过 `web` 反向代理；API 不可用时入口返回 5xx（反向代理连接失败为 502），与 API 容器内的本地健康检查分别定位代理层与 API 层。
- 空库首次启动时引导管理员配置缺失或非法、或数据库在 API 启动时不可连接/迁移失败时，API 宿主启动失败并退出进程，`restart: unless-stopped` 会反复重启该容器；初始启动时 `web` 会等待 `api` 健康后才启动。
- `restart: unless-stopped` 只重启退出的容器，不对 unhealthy 容器重启；人工 `docker compose stop` 的容器不会被自动拉起。
- 启动闸门与引导失败条件的实现见 `PlatformGovernanceDatabaseInitializer`（`backend/src/Modules/PlatformGovernance/WeWant.Iot.PlatformGovernance/Persistence/PlatformGovernanceDatabaseInitializer.cs`）与 `BootstrapAdminService`（`backend/src/Modules/PlatformGovernance/WeWant.Iot.PlatformGovernance/Features/Bootstrap/BootstrapAdminService.cs`）；修改启动、迁移或引导行为时同步本节。

## 入口与证书准备

- 证书与私钥由部署实施方提供，不假设 ACME 自动签发。将服务证书或完整链（含所需中间证书）与对应私钥放到 `deploy/compose/certs/`，文件名固定为 `server.crt` 与 `server.key`。该目录被仓库忽略，仓库不提交任何证书或私钥。
- `web` 容器将 `deploy/compose/certs/` 只读挂载到 `/etc/nginx/certs`，Nginx 以非 root 用户 UID 101 运行。证书目录须对该用户可遍历（如目录权限 `755`），证书与私钥须对该用户可读且私钥不得全局可读（Linux 上可 `chown 101:101 deploy/compose/certs/server.crt deploy/compose/certs/server.key`，或保持属组 101 可读的 `640`）。证书缺失或不可读时 `web` 容器启动失败并反复退出。
- 入口只发布 HTTPS，TLS 协议为 TLSv1.2/TLSv1.3，并返回 HSTS 头；替换/续期证书时覆盖 `server.crt` 与 `server.key`（保持文件名与权限），再执行以下命令让 Nginx 重新加载：

  ```bash
  docker compose -f deploy/compose/compose.yaml restart web
  ```

- 本地与测试使用自签证书放在未跟踪目录，不假设外部 CA：

  ```bash
  mkdir -p deploy/compose/certs
  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 365 \
    -subj "/CN=localhost" -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" \
    -keyout deploy/compose/certs/server.key -out deploy/compose/certs/server.crt
  chown 101:101 deploy/compose/certs/server.key deploy/compose/certs/server.crt
  ```

  无法调整属主时（例如 Windows 开发机），在本地未跟踪目录中至少保证容器用户可读（本地自签临时文件可设为 `644`）；使用完毕删除该目录，不提交证书或私钥。自签证书仅用于本地与测试，生产入口应使用部署方证书并让客户端信任其证书链。

## 配置与密钥

- 部署方将 `deploy/compose/.env.example` 复制为同目录的 `deploy/compose/.env` 并收紧权限（`chmod 600`）。`.env`、`.env.*` 与 `deploy/compose/certs/` 均被仓库忽略；填写后的 `.env`、证书与私钥不提交，也不写入 issue、日志或对话。
- `.env.example` 逐项列出部署所需键名、必填或可选、格式与获取方式，不含真实值。后端配置键统一使用双下划线形式（如 `Platform__TenantId`），与后端配置源一一对应，权威清单、语义、默认值与约束见 [backend.md](backend.md#配置)。
- Compose 默认把同目录 `.env` 经 `env_file` 注入 `api`，并用它插值 PostgreSQL 凭据、端口、入口端口、内部网络地址与日志轮转参数。隔离验证时用 `--env-file <文件>` 指定 Compose 插值文件，并用 `WEWANT_ENV_FILE=<文件>` 环境变量让 `api` 的 `env_file` 读取同一文件；隔离验证必须同时使用独立 Compose 项目名（`-p`）与临时卷，结束后只清理本次项目，不得读取或修改持久化栈的 `.env`、证书与数据卷。
- `postgres` 服务只接收 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD` 三项凭据；`api` 的 `ConnectionStrings__Platform` 由 Compose 按这三项生成（主机为服务名 `postgres`、端口 5432），无需在 `.env` 中重复填写。转发头信任地址由 Compose 按 `WEWANT_WEB_IP` 注入 `Platform__Http__TrustedProxies__0`，无需另配。
- `.env.example` 中的必填键缺失或非法时：Compose 在插值 `POSTGRES_*`、`WEWANT_*` 时直接报错；其余配置由 API 在启动校验阶段报出具体键并让宿主启动失败，不静默运行在错误站点身份、连接串或密钥上。引导管理员配置在空库首次启动时校验，非法同样让宿主启动失败。

### 配置键说明

下表覆盖 `deploy/compose/.env.example` 的全部键。值的填写形式均为单行键值，不在值中换行。

#### Compose 与 PostgreSQL

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `POSTGRES_DB` | 必填 | PostgreSQL 数据库名（英文标识）；空数据卷首次启动时由 PostgreSQL 创建。请使用专用应用库名，不设为维护库 `postgres`（备份恢复的重建步骤以 `postgres` 为维护库）。随数据卷固定保留。 |
| `POSTGRES_USER` | 必填 | PostgreSQL 账号；空数据卷首次启动时由 PostgreSQL 创建，并用于 API 连接串与备份恢复。随数据卷固定保留。 |
| `POSTGRES_PASSWORD` | 必填 | PostgreSQL 密码。用 `openssl rand -hex 24` 等生成随机密码，建议只用字母、数字与 `-`、`_`，避免 `;` 与 `$`（会干扰连接串与变量解析）。随数据卷固定保留，不提交、不记录。 |
| `POSTGRES_PORT` | 可选，默认 `5432` | PostgreSQL 在部署机上的发布端口（容器内 5432），默认只绑定回环地址；被占用时修改为现场允许的端口。 |
| `POSTGRES_BIND_ADDRESS` | 可选，默认 `127.0.0.1` | PostgreSQL 发布绑定地址。改成非回环地址会把数据库暴露到网络，须按现场网络策略配套防火墙与访问控制。 |

#### 容器日志轮转

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `LOG_MAX_SIZE` | 可选，默认 `10m` | json-file 单个日志文件上限（如 `10m`、`50m`），按宿主机磁盘容量与留存要求调整。 |
| `LOG_MAX_FILE` | 可选，默认 `3` | json-file 保留的日志文件数（正整数）；与 `LOG_MAX_SIZE` 共同约束单容器日志占用。 |

#### 同源 HTTPS 入口与内部网络

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `WEB_HTTPS_PORT` | 可选，默认 `443` | Web 入口在部署机上发布的 HTTPS 端口（容器内监听 8443）。入口是唯一对外发布端口；改为非 443 时访问地址与 TLS 校验须带端口。 |
| `WEWANT_NETWORK_SUBNET` | 必填 | Compose 内部 `bridge` 网络子网（CIDR，`地址/前缀长度`），由部署方按现场网络规划分配，避免与宿主机现有网段、现有 Docker 网络及现场网络冲突，并足以容纳 Web、API 与 PostgreSQL 地址。 |
| `WEWANT_WEB_IP` | 必填 | Web 入口容器在内部网络中的固定 IPv4 地址，须落在 `WEWANT_NETWORK_SUBNET` 内并为 API 与 PostgreSQL 的动态分配留出地址。Compose 同时将它注入 `Platform__Http__TrustedProxies__0`；API 只信任该地址发来的 `X-Forwarded-Proto` 与 `X-Forwarded-Host`，不要改为通配或填入其他代理地址。 |

#### 站点身份

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `Platform__TenantId` | 必填 | 租户 UUID（非空），由部署方分配；可用 `uuidgen` 或 `cat /proc/sys/kernel/random/uuid` 生成。与数据卷、数据库凭据和签名密钥配对，变更后不得继续使用旧数据卷。 |
| `Platform__FactoryId` | 必填 | 工厂 UUID（非空），由部署方分配与保留，填写方式同租户 UUID。 |
| `Platform__FactoryTimeZone` | 必填 | 工厂时区 IANA 标识（如 `Asia/Shanghai`），必须可解析；API 镜像已带 tzdata。含义与时间口径见 [backend.md](backend.md#配置) 与 [ADR-0020](../adr/0020-identity-and-time.md)。 |

#### 认证与签名密钥

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `Platform__Auth__SigningKeyId` | 必填 | 当前 ES256 签名密钥标识（任意非空标识，建议英文、数字与短横线）；轮换密钥时更换。 |
| `Platform__Auth__SigningKey` | 必填 | 当前 ES256（P-256）私钥：单行 Base64 PKCS#8 DER，或单行 PEM（不得含换行）。生成单行 Base64 PKCS#8：`openssl ecparam -name prime256v1 -genkey -noout \| openssl pkcs8 -topk8 -nocrypt -outform DER \| base64 -w0`。私钥只存入 `.env`，不进仓库、日志或备份说明。 |
| `Platform__Auth__RetiredSigningKeys__<旧密钥标识>` | 可选，默认无 | 已轮换旧密钥公钥映射。按需在 `.env` 取消注释并把 `<旧密钥标识>` 换成旧密钥标识（不能与当前 `SigningKeyId` 相同），值为旧 P-256 公钥：单行 Base64 SubjectPublicKeyInfo DER 或单行 PEM；导出命令 `openssl pkey -in <旧私钥文件> -pubout -outform DER \| base64 -w0`。轮换时更换 `SigningKeyId`/`SigningKey`，把旧公钥保留在该映射中直到旧密钥签发的 access 令牌全部过期，再移除旧公钥项。 |

#### 引导管理员（空库首次启动）

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `Platform__Auth__BootstrapAdmin__Username` | 空库首次启动必填 | 账号表为空时创建的首个管理员登录名；账号表非空时忽略。创建成功后从 `.env` 删除。 |
| `Platform__Auth__BootstrapAdmin__Password` | 空库首次启动必填 | 引导管理员初始密码（15–128 个码点，不命中弱密码清单及账号、产品上下文词；建议用 `openssl rand -base64 24` 等生成随机密码）。不进入日志；创建成功后从 `.env` 删除。 |
| `Platform__Auth__BootstrapAdmin__DisplayName` | 可选 | 引导管理员显示名，缺省用登录名；创建成功后随另外两项一并从 `.env` 删除。 |

#### 可选后端配置

以下键在 `.env.example` 中默认注释，按需取消注释填写；完整语义、默认值与约束以 [backend.md](backend.md#配置) 为准。

| 键 | 必填/可选 | 含义、格式与填写方式 |
|----|-----------|----------------------|
| `Platform__Persistence__ApplyMigrationsOnStartup` | 可选，默认 `true` | 启动时在 PostgreSQL advisory lock 下自动应用迁移；设为 `false` 时须由部署外部执行迁移。升级流程依赖默认开启的自动迁移。 |
| `Platform__Auth__AccessTokenLifetime` | 可选 | access 令牌有效期，`TimeSpan` 格式（如 `00:15:00`）；默认值及必须为正且不超过 refresh 空闲有效期的约束见 [backend.md](backend.md#配置)。 |
| `Platform__Auth__RefreshTokenIdleLifetime` | 可选 | refresh 令牌空闲有效期，`TimeSpan` 格式；默认值及必须为正且不超过绝对有效期的约束见 [backend.md](backend.md#配置)。 |
| `Platform__Auth__RefreshTokenAbsoluteLifetime` | 可选 | refresh 令牌与会话绝对有效期，`TimeSpan` 格式（如 `7.00:00:00`）；默认值及约束见 [backend.md](backend.md#配置)。 |
| `Platform__Auth__RefreshReuseGrace` | 可选 | refresh 轮换宽限期，`TimeSpan` 格式；默认值与约束见 [backend.md](backend.md#配置)。 |
| `Platform__Cors__AllowedOrigins__<序号>` | 可选，默认空集合 | 跨域来源白名单，序号从 `__0` 递增（键形如 `Platform__Cors__AllowedOrigins__0`），值为完整来源 `协议://主机[:端口]`（不含路径）。同源 HTTPS 入口部署无需配置，空集合不放行任何跨域来源；仅独立跨域前端时按项填写。 |
| `Platform__MaxRequestBodySizeBytes` | 可选 | 请求体上限（字节，正整数）；默认值见 [backend.md](backend.md#配置)。入口不保留第二份上限，由 API 统一执行。 |

#### 由 Compose 派生或固定的变量

以下变量不在 `.env.example` 中由部署方填写，由 Compose 编排生成或固定：

- `ConnectionStrings__Platform`：由 Compose 按 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD` 生成指向 `postgres:5432` 的连接串；不要在 `.env` 中另填连接串。
- `Platform__Http__TrustedProxies__0`：由 Compose 按 `WEWANT_WEB_IP` 注入，不要在 `.env` 中另配可信代理列表。
- `ASPNETCORE_ENVIRONMENT`：Compose 固定为 `Production`，不要改为 `Development`；生产环境 HSTS 与安全默认依赖该值。
- `WEWANT_ENV_FILE`：Compose 插值变量，选择 `api` 的 `env_file` 路径，默认同目录 `.env`；仅隔离验证时设为临时配置文件路径，与 `--env-file` 指向同一文件。

## 首次启动与引导管理员

1. 准备配置：将 `.env.example` 复制为同目录 `.env` 并设为 600 权限，按模板与[配置键说明](#配置键说明)逐项填写必填键；密钥与口令不要留在对话、日志或提交中。

   ```bash
   cp deploy/compose/.env.example deploy/compose/.env
   chmod 600 deploy/compose/.env
   ```

2. 准备证书：按[入口与证书准备](#入口与证书准备)放置部署方提供的 `deploy/compose/certs/server.crt` 与 `server.key`，或使用文档化命令生成本地自签证书（仅本地与测试）。

3. 从源码构建镜像并启动栈：

   ```bash
   docker compose -f deploy/compose/compose.yaml build api web
   docker compose -f deploy/compose/compose.yaml up -d --no-build
   ```

4. 观察健康状态：

   ```bash
   docker compose -f deploy/compose/compose.yaml ps
   ```

   `postgres` 变为 healthy 后 `api` 才会启动，`api` 变为 healthy 后 `web` 才会启动。API 启动时在 PostgreSQL advisory lock 下自动应用迁移（`Platform__Persistence__ApplyMigrationsOnStartup` 默认 `true`）；迁移失败、配置缺失或非法时宿主启动失败并退出。空库首次启动按 `Platform__Auth__BootstrapAdmin__Username` 与 `Platform__Auth__BootstrapAdmin__Password` 创建唯一引导管理员并写入审计与安全事件；账号表非空时忽略引导管理员配置。启动与迁移结果可在 `docker compose -f deploy/compose/compose.yaml logs api` 查看。启动失败条件与源码位置见[健康语义](#健康语义)。

5. 验证运行面（自签证书用 `--cacert deploy/compose/certs/server.crt`，部署方证书按其 CA 校验；入口端口按 `WEB_HTTPS_PORT`，非 443 时把 `https://localhost` 改为 `https://localhost:<端口>`）：

   ```bash
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/ | head -n 1
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/health/live
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/health/ready
   docker compose -f deploy/compose/compose.yaml exec api curl -fsS http://127.0.0.1:8080/health/live
   psql -h 127.0.0.1 -p <POSTGRES_PORT> -U <POSTGRES_USER> -d <POSTGRES_DB> -c 'select 1'
   ```

   HTTPS 入口的静态资源与两条健康检查都应返回 200；`POSTGRES_PORT` 默认 5432。本机工具经 `127.0.0.1` 与 `.env` 中的数据库凭据可连接 PostgreSQL（没有宿主机 `psql` 时可在容器内验证：`docker compose -f deploy/compose/compose.yaml exec postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "select 1"'`）。API 不在宿主机发布端口，直接访问 API 不可达；PostgreSQL 默认只发布到回环地址。浏览器经 HTTPS 入口用引导管理员登录、刷新、登出与改密，响应带 HSTS，refresh Cookie 为 `__Secure-wewant_refresh`（`HttpOnly`、`Secure`、`SameSite=Lax`、`Path=/api/v1/auth`），CORS 白名单默认保持空集合。引导管理员首次登录带强制改密标记（`passwordChangeRequired`），须立即修改初始密码后再使用其他接口。

6. 确认引导管理员创建成功后，从 `.env` 删除 `Platform__Auth__BootstrapAdmin__Username`、`Platform__Auth__BootstrapAdmin__Password` 与可选显示名，再重建 API 容器使容器环境不再携带初始口令：

   ```bash
   docker compose -f deploy/compose/compose.yaml up -d --no-build --force-recreate api
   ```

   非空库忽略引导管理员配置，后续启动不再需要这三项；修改这组配置不会重置已存在账号。若空库首次启动配置缺失或非法，先修正配置再启动，不要把引导口令长期留在部署环境中。

## 部署验收

`pnpm check:deploy` 是产品栈的黑盒部署验收冒烟，需要可用的 Docker（Docker Engine 或 Docker Desktop 与 Compose v2）以及用于生成临时自签证书的 `openssl`：

- 从源码构建 `wewant-iot/api` 与 `wewant-iot/web` 镜像；
- 在操作系统临时目录生成临时部署配置：临时自签证书（`CN=localhost`，SAN 覆盖 `localhost` 与 `127.0.0.1`，只读挂载到入口容器）、随机 ES256 签名密钥、临时租户与工厂 UUID、临时引导管理员用户名与随机口令、临时 PostgreSQL 凭据、空闲的宿主机 HTTPS 与 PostgreSQL 回环端口、不与现有 Docker 网络冲突的内部子网与入口固定地址；
- 以独立的 Compose 项目名（`wewant-iot-smoke-<随机>`）、隔离端口与临时命名卷启动隔离栈，不读取或修改 `deploy/compose/.env`、`deploy/compose/certs/` 与任何已有部署的容器、网络或数据卷；临时证书只读挂载到入口容器，不落入 `deploy/compose/certs/`，也不改动基线 `compose.yaml`；
- 等待 `postgres` healthy → `api` healthy → `web` running 后，使用临时自签证书做 CA 校验（不关闭证书校验）经 HTTPS 入口断言：`GET /health/live` 与 `GET /health/ready` 返回 200；引导管理员 `POST /api/v1/auth/login` 返回 200 的 `SessionGrant` 并设置 `__Secure-wewant_refresh`（`HttpOnly`、`Secure`、`SameSite=Lax`、`Path=/api/v1/auth`）；同源 Origin 下 `POST /api/v1/auth/refresh` 返回 200 并轮换 Cookie；`POST /api/v1/auth/logout` 返回 204 并清除 Cookie；宿主机回环临时端口可连接 PostgreSQL；
- 任一步骤失败时输出本次隔离项目的各容器状态与日志，以定位入口代理、API 启动或健康检查问题；
- 无论成功、失败或中断，结束时只针对本次隔离项目停止并删除容器、网络与临时卷，并删除临时目录与临时证书/配置。运行后本机不应残留本次冒烟的项目资源。

### 定时部署检查

独立工作流 `.github/workflows/deploy-check.yml` 的固定作业名为 **部署检查**：仅每日 UTC 定时与 `workflow_dispatch` 手动触发时对主干复用同一条 `pnpm check:deploy`，不随 PR 触发，也不纳入 PR 合并检查或主干保护的必需状态检查。失败时由 `pnpm check:deploy` 输出各容器日志并清理本次隔离栈与临时资源；工作流触发与作业名口径见 [toolchain.md](toolchain.md#钩子与-ci)。

### 部署验收与端到端测试分工

`pnpm check:deploy` 与 `pnpm check:e2e` 复用同一套临时隔离栈编排（临时自签证书、临时配置、空闲端口、独立项目名与临时卷、构建起停、健康等待与清理），不读取或修改 `deploy/compose/.env`、`deploy/compose/certs/` 与已有命名卷，结束时只清理本次项目；两者互不替代：

- `pnpm check:deploy` 是不打开浏览器的部署形态与协议冒烟，用临时自签证书做严格 CA 校验，覆盖 HTTPS 入口健康、认证/刷新/登出 Cookie 契约与数据库回环端口可连接，按每日定时与手动触发运行。
- `pnpm check:e2e` 经同源 HTTPS 入口运行真实 Chromium 黑盒用例，只在测试上下文放宽临时自签证书的信任校验，保留 HTTPS 协议与 `Secure` Cookie 语义；覆盖浏览器独有的 Cookie 执行、真实路由与刷新后会话恢复、跨标签刷新串行与登出同步等行为。每次运行从空库开始，临时配置的引导管理员由全局 setup 完成一次强制改密后作为只读基线；失败时保留 Playwright trace、失败截图与 api/web/postgres 容器日志到系统临时目录并打印路径（CI 作为 artifact 上传），成功不留产物，结束时清理隔离栈与临时目录。分层判据、数据规则与选择器契约见 [web.md](web.md#浏览器端到端测试) 与 [ADR-0031](../adr/0031-browser-end-to-end-testing.md)。

## 备份与恢复

基线不内置备份容器、定时备份或独立迁移作业；备份与恢复以本文档化的 `pg_dump`、`pg_restore` 操作步骤为准，需要周期备份时由部署方在宿主机用外部调度调用同样的命令。备份文件包含账号凭据哈希、会话、令牌密文与审计数据，按敏感数据管理：只存放在仓库外受控目录，限制访问权限，必要时加密或异地保存，不提交仓库，不粘贴到 issue、日志或对话。

### 备份

将备份写到仓库外目录（下面以 `/var/backups/wewant-iot` 为例，按现场受控目录调整），目录与文件限制为运维账号可读写：

```bash
BACKUP_DIR=/var/backups/wewant-iot
mkdir -p "$BACKUP_DIR"
chmod 700 "$BACKUP_DIR"
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
BACKUP_FILE="$BACKUP_DIR/wewant-iot-$STAMP.dump"
docker compose -f deploy/compose/compose.yaml exec -T postgres \
  sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom' > "$BACKUP_FILE"
chmod 600 "$BACKUP_FILE"
```

`-T` 关闭 TTY 以便重定向到宿主机文件；`postgres` 容器内的 `POSTGRES_USER`、`POSTGRES_DB` 环境变量与 `.env` 一致，无需在宿主机另配客户端。`--format=custom` 生成可由 `pg_restore` 恢复的归档，包含 schema、迁移历史与全部表数据。备份后可检查归档可读：

```bash
docker compose -f deploy/compose/compose.yaml exec -T postgres \
  sh -c 'pg_restore --list' < "$BACKUP_FILE" | head -n 10
```

### 恢复

恢复前确认 `.env` 中的站点身份、签名密钥、数据库凭据与数据卷/备份配套且与备份来源一致；不兼容的配置组合不得继续使用旧数据或备份。恢复期间停止 `api` 与 `web`，只保留 `postgres` 运行，避免应用写入或启动迁移与恢复并发；恢复完成后由 API 启动流程重新连接数据库。

**空库恢复**（数据卷丢失、重建数据卷或新建空数据库时）：

```bash
BACKUP_FILE=/var/backups/wewant-iot/wewant-iot-<时间戳>.dump
docker compose -f deploy/compose/compose.yaml up -d --no-build postgres
# 待下一条命令输出中 postgres 为 healthy 后再导入
docker compose -f deploy/compose/compose.yaml ps postgres
docker compose -f deploy/compose/compose.yaml exec -T postgres \
  sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner --no-privileges --exit-on-error' < "$BACKUP_FILE"
```

数据卷不存在时 `up -d --no-build postgres` 会创建并初始化空数据卷与 `POSTGRES_DB` 指定的空库；确认 `postgres` 为 healthy 后向空库导入备份。`--exit-on-error` 遇到错误立即失败，不要忽略恢复错误继续启动。若旧数据卷仍在但确认要丢弃（只应在已确认备份可用后执行），先 `docker compose -f deploy/compose/compose.yaml down` 再显式删除该工程的命名卷，随后按上述空库恢复步骤启动新的空卷；常规 `down` 不会删除命名卷。

**覆盖恢复**（数据库仍存在，用备份替换现有全部数据时）：

```bash
docker compose -f deploy/compose/compose.yaml stop api web
docker compose -f deploy/compose/compose.yaml exec -T postgres \
  sh -c 'psql -U "$POSTGRES_USER" -d postgres -v ON_ERROR_STOP=1 \
    -c "DROP DATABASE IF EXISTS \"$POSTGRES_DB\" WITH (FORCE);" \
    -c "CREATE DATABASE \"$POSTGRES_DB\" OWNER \"$POSTGRES_USER\";"'
docker compose -f deploy/compose/compose.yaml exec -T postgres \
  sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner --no-privileges --exit-on-error' < "$BACKUP_FILE"
docker compose -f deploy/compose/compose.yaml up -d --no-build
```

覆盖恢复以 `postgres` 维护库重建 `POSTGRES_DB`，`WITH (FORCE)` 会断开该库上的残留连接，因此先停止 `api` 与 `web`；若 `POSTGRES_DB` 本身命名为 `postgres`，请改用其他维护库（如 `template1`）执行重建命令。删除重建后数据库为空，再由 `pg_restore` 完整导入备份，避免旧对象与旧迁移状态残留。

**恢复后验证与迁移行为：**

1. 启动栈并确认健康：`docker compose -f deploy/compose/compose.yaml up -d --no-build` 与 `docker compose -f deploy/compose/compose.yaml ps`；等待 `postgres`、`api` healthy，`web` 运行。
2. 经 HTTPS 入口验证 `/health/live` 与 `/health/ready` 返回 200，并用已知账号登录确认会话链路与业务数据可读；可核对表行数与迁移历史，例如：

   ```bash
   docker compose -f deploy/compose/compose.yaml exec -T postgres \
     sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select count(*) from platform_governance.accounts; select \"MigrationId\" from platform_governance.__ef_migrations_history order by 1"'
   ```

3. 迁移启动行为：备份包含 `platform_governance.__ef_migrations_history`。恢复同版本备份时 API 启动识别迁移已应用，不重复执行；恢复旧版本备份时 API 启动在 PostgreSQL advisory lock 下自动应用尚未应用的迁移后再提供服务；迁移失败或数据库不可连接时 API 启动失败并按 `restart: unless-stopped` 重启，不静默在未完成迁移的库上提供服务。

## 升级与回退

部署基线只支持向前升级；升级前必须备份数据库并记录当前镜像版本。基线不提供自动回滚、新旧版本并行或保留已迁移数据的镜像降级；回退方式固定为「恢复升级前旧镜像 + 恢复升级前备份」，升级后到回退之间的新写入会随备份恢复丢失。

### 升级步骤

1. 备份数据库并记录当前镜像版本（保留升级前镜像标签供回退使用）：

   ```bash
   BACKUP_DIR=/var/backups/wewant-iot
   STAMP=$(date -u +%Y%m%dT%H%M%SZ)
   UPGRADE_TAG="pre-upgrade-$STAMP"
   BACKUP_FILE="$BACKUP_DIR/wewant-iot-pre-upgrade-$STAMP.dump"
   docker compose -f deploy/compose/compose.yaml exec -T postgres \
     sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom' > "$BACKUP_FILE"
   chmod 600 "$BACKUP_FILE"
   docker compose -f deploy/compose/compose.yaml images
   docker image inspect --format '{{.Id}}' wewant-iot/api wewant-iot/web
   docker tag wewant-iot/api "wewant-iot/api:$UPGRADE_TAG"
   docker tag wewant-iot/web "wewant-iot/web:$UPGRADE_TAG"
   ```

   记录 `UPGRADE_TAG` 与 `BACKUP_FILE` 供回退使用；`docker image inspect` 输出的镜像 ID 也可在旧标签丢失时用于找回镜像。

2. 更新代码或镜像并重启 `api` 与 `web`（不重建 `postgres` 容器，数据卷不变）：

   ```bash
   # 从源码部署：更新代码后重新构建镜像
   docker compose -f deploy/compose/compose.yaml build api web
   docker compose -f deploy/compose/compose.yaml up -d --no-build --force-recreate api web
   ```

   若部署采用现成的 `wewant-iot/api`、`wewant-iot/web` 镜像，先替换/拉取镜像再执行上面的 `up -d --no-build --force-recreate api web`。`postgres` 保持运行，数据卷与其中数据保留。

3. 观察启动与迁移结果：

   ```bash
   docker compose -f deploy/compose/compose.yaml ps
   docker compose -f deploy/compose/compose.yaml logs --tail=100 api
   ```

   API 启动时在 PostgreSQL advisory lock 下自动应用迁移（依赖 `Platform__Persistence__ApplyMigrationsOnStartup` 保持默认 `true`）；迁移失败、配置非法或空库引导配置非法时宿主启动失败并退出，容器按 `restart: unless-stopped` 反复重启，健康检查不通过，入口经反向代理返回 5xx，不会以未完成迁移的状态提供服务。发现启动失败时查看日志中的具体原因，修复后重试，或按下面步骤回退到升级前状态。

4. 升级后验证：等待 `postgres`、`api` healthy 与 `web` 运行，经 HTTPS 入口验证 `/health/live`、`/health/ready` 返回 200，用账号登录确认既有数据保留，并按发布说明验证新版本行为。

### 回退步骤

升级失败或升级后需要退回时，使用升级前记录的 `UPGRADE_TAG` 与 `BACKUP_FILE`：

1. 停止应用服务，保留 `postgres` 运行：

   ```bash
   docker compose -f deploy/compose/compose.yaml stop api web
   ```

2. 恢复升级前备份：按[恢复](#恢复)的「覆盖恢复」步骤，用 `$BACKUP_FILE` 删除并重建数据库后执行 `pg_restore`（`api` 与 `web` 已停止，不再重复停止）；恢复完成后数据库回到升级前状态。

3. 把旧镜像标签恢复为当前镜像，并重建 `api` 与 `web`：

   ```bash
   docker tag "wewant-iot/api:$UPGRADE_TAG" wewant-iot/api
   docker tag "wewant-iot/web:$UPGRADE_TAG" wewant-iot/web
   docker compose -f deploy/compose/compose.yaml up -d --no-build --force-recreate api web
   ```

   若 `pre-upgrade-<时间戳>` 标签已不在，可用升级时记录的旧镜像 ID 执行 `docker tag <旧镜像ID> wewant-iot/api` 与 `docker tag <旧镜像ID> wewant-iot/web`。不要只回退镜像而保留已迁移的数据，也不要只恢复数据库而继续运行新镜像。

4. 回退后验证：等待 `postgres`、`api` healthy 与 `web` 运行，经 HTTPS 入口验证 `/health/live`、`/health/ready` 返回 200，确认账号与既有数据恢复到升级前备份状态；容器实际镜像 ID 与升级前记录一致。回退后确认无需保留的 `pre-upgrade-<时间戳>` 镜像标签可在后续按运维清理。

## 排障与日志查看

常用入口：

```bash
docker compose -f deploy/compose/compose.yaml ps -a
docker compose -f deploy/compose/compose.yaml logs -f web
docker compose -f deploy/compose/compose.yaml logs -f api
docker compose -f deploy/compose/compose.yaml logs -f postgres
docker compose -f deploy/compose/compose.yaml logs --tail=200 api
docker compose -f deploy/compose/compose.yaml config
```

`docker compose config` 会展开并显示 `.env` 中的口令、连接串与签名私钥，只应在受控终端执行，不要把输出粘贴到 issue、日志或对话；需要核对生效配置时只截取非敏感字段。`ps -a` 查看容器状态、健康状态与退出码；`logs` 查看各服务控制台输出；容器级状态也可用 `docker inspect` 查看。

常见现象与定位：

- `docker compose up` 直接报错：多为 `.env` 必填键缺失（`POSTGRES_*`、`WEWANT_*` 等插值失败）、端口被占用（调整 `WEB_HTTPS_PORT`、`POSTGRES_PORT`）或内部子网冲突（调整 `WEWANT_NETWORK_SUBNET`、`WEWANT_WEB_IP` 与现场网络策略）。
- `api` 反复退出或重启：查看 `logs api`。日志会报出缺失/非法的具体配置键、数据库不可连接、迁移失败或引导管理员配置校验失败。修正 `.env` 后重建 API 容器（`up -d --no-build --force-recreate api`）；数据库或迁移问题按[备份与恢复](#备份与恢复)与升级回退口径处理。
- `api` 进程运行但 unhealthy：`/health/ready` 依赖平台治理数据库连通性；数据库不可达时 `/health/ready` 返回 503、`/health/live` 仍返回 200，容器不会被自动重启，数据库恢复后健康状态恢复。检查 `postgres` 容器状态、日志、连接凭据与端口/绑定地址；若数据库在 API 启动时不可用，API 会在启动阶段失败并反复重启，与运行期 unhealthy 区分处理。
- `web` 反复退出：查看 `logs web`，多为 `server.crt`/`server.key` 缺失、不可读或内容不匹配，或容器用户 UID 101 无法读取证书；按[入口与证书准备](#入口与证书准备)修正文件、属主与权限后重建或重启 `web`。
- 入口 HTTPS 可访问但 `/health/*` 或 `/api/*` 返回 502/503：入口代理正常而 `api` 未就绪或不可用；检查 `ps` 中 `api` 状态与 `logs api`，不要直接把 API 端口发布到宿主机。
- 登录、刷新、登出或安全头异常：确认浏览器访问的是同源 HTTPS 入口而非直接访问 API；确认 `WEWANT_WEB_IP` 与入口容器实际地址一致，否则转发头不被 API 信任，会导致协议/主机还原错误、`__Secure-` Cookie 或 Origin 同源校验失败；不要放宽 CORS 白名单或 Cookie 属性来绕过。
- 备份/恢复失败：确认 `BACKUP_FILE` 指向可读的 `pg_restore` custom 格式归档且路径正确，恢复时 `api`/`web` 已停止、`postgres` 处于 healthy；`--exit-on-error` 报错时按错误修复环境后重新执行，不要跳过错误继续启动。

## 日志契约与 OTel 兼容

- 所有服务只写容器 stdout/stderr，不写容器内滚动日志文件；Docker `json-file` 驱动统一采集，默认 `max-size: 10m`、`max-file: 3`，由 `.env` 的 `LOG_MAX_SIZE`、`LOG_MAX_FILE` 覆盖。基线不引入日志聚合服务或 collector。
- API 控制台日志为单行结构化 JSON，时间戳用 UTC（`UseUtcTimestamp`），请求日志作用域携带 `traceId`、`tenantId`、`factoryId`、`method`、`path`；`traceId` 为 W3C 32 位十六进制并在 Problem 响应中作为 `traceId` 返回，可用于日志与错误响应关联。健康探针不进入请求日志，未预期异常只在边界记录一次，密钥、密码、令牌与凭据不进入日志。
- PostgreSQL 与 Nginx 使用各自原生控制台日志格式输出到 stdout/stderr，由 Docker `json-file` 驱动采集并同样受日志轮转约束；API 日志保持上述结构化 JSON 契约。
- OTel 兼容：日志保持单行 JSON、UTC 时间戳与可解析的 W3C `traceId`，且不依赖容器内文件。接入 OTel 时可通过运行时采集容器 stdout 转发，或为后端增加 OTLP 导出与可选 collector 服务，不改变现有日志契约与部署拓扑；基线不预建 collector、不新增日志端口或占位服务。

## 数据卷与配置配对

- 命名卷 `postgres-data` 中的数据与站点身份、签名密钥及数据库凭据绑定：持久化栈必须成对保留该卷与同一份 `deploy/compose/.env`（`Platform__TenantId`、`Platform__FactoryId`、`Platform__Auth__SigningKeyId`/`SigningKey` 与 `POSTGRES_*`）。更换上述配置后不得继续使用旧数据卷，应按新站点重新初始化数据卷与引导管理员。
- 备份文件同样与站点配置配对：恢复时必须使用与备份来源一致的站点身份、签名密钥与数据库凭据，不把备份导入不匹配的新站点配置。
- 使用临时配置（部署验收或隔离验证）时必须同时使用独立 Compose 项目名与临时卷，结束后清理，不得连接持久化栈的命名卷；`WEWANT_ENV_FILE` 指向的临时配置只与独立项目名和临时卷配套使用。
- 清空数据只能显式执行 `docker compose -f deploy/compose/compose.yaml down -v`；常规 `down`、容器重建与 `up -d` 保留命名卷与其中数据。执行 `down -v` 前确认已有可用备份。

## 日常开发

日常开发使用本机工具链（Vite、dotnet 原生运行）；只需数据库时用 Compose 单起 PostgreSQL：

```bash
docker compose -f deploy/compose/compose.yaml up -d postgres
```

此时 `.env` 至少填写 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD`（其余键可留空或按需填写），本机原生运行的 API 通过环境变量或命令行提供其余配置并连接 `127.0.0.1:5432`。停止数据库用 `docker compose -f deploy/compose/compose.yaml down postgres`；数据保留在命名卷中，需要连同数据清除时显式使用 `down -v`。

## 边界

本文档与 `deploy/compose/` 覆盖部署基线的实施与操作口径；部署基线的范围、未包含的能力与不做什么以 [ADR-0030](../adr/0030-deployment-baseline.md)「不做什么」为准（例如原生安装形态、镜像仓库发布与版本标签、自动备份与自动回滚、HA/集群、OTel collector 与日志聚合、ACME 自动签发、ARM64 与信创适配均不在基线内）。
