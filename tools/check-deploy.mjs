// 部署验收冒烟：从源码构建镜像，在系统临时目录生成临时隔离配置，以独立 Compose 项目启动产品栈，
// 经 HTTPS 入口验证健康、认证闭环与数据库回环端口，失败输出容器日志，结束时清理全部现场。
// 只使用系统临时目录与独立项目名/端口/临时卷，不读取或修改仓库内 .env、证书与已有部署的资源。
import https from 'node:https';
import net from 'node:net';

import { createDeployStack } from './deploy-stack.mjs';

const REFRESH_COOKIE_NAME = '__Secure-wewant_refresh';
const COOKIE_PATH = '/api/v1/auth';
const ORIGIN_HOST = '127.0.0.1';

const log = (message) => console.log(`[部署冒烟] ${message}`);
const claimError = (message) => console.error(`[部署冒烟] ${message}`);

const stack = createDeployStack({
  log,
  errorLog: claimError,
  diagnosticsError: (message) => console.error(message),
  signalCleanupTarget: '冒烟资源',
  diagnosticsTitle: '部署冒烟失败诊断',
});

stack.installSignalHandlers();

function check(condition, message) {
  if (!condition) throw new Error(`断言失败：${message}`);
}

function httpsRequest({ port, method = 'GET', requestPath, headers = {}, body, certPem }) {
  return new Promise((resolve, reject) => {
    const payload = body === undefined ? null : Buffer.from(body, 'utf8');
    const request = https.request(
      {
        host: ORIGIN_HOST,
        port,
        method,
        path: requestPath,
        ca: certPem,
        rejectUnauthorized: true,
        timeout: 20000,
        headers: {
          Host: `${ORIGIN_HOST}:${port}`,
          ...(payload
            ? { 'Content-Type': 'application/json', 'Content-Length': String(payload.length) }
            : {}),
          ...headers,
        },
      },
      (response) => {
        const chunks = [];
        response.on('data', (chunk) => chunks.push(chunk));
        response.on('end', () => {
          resolve({
            status: response.statusCode,
            headers: response.headers,
            body: Buffer.concat(chunks).toString('utf8'),
          });
        });
      },
    );
    request.on('timeout', () => request.destroy(new Error('HTTPS 请求超时')));
    request.on('error', reject);
    if (payload) request.write(payload);
    request.end();
  });
}

function tcpConnect(host, port, timeoutMilliseconds = 10000) {
  return new Promise((resolve, reject) => {
    const socket = net.createConnection({ host, port });
    const timer = setTimeout(() => {
      socket.destroy();
      reject(new Error(`连接 ${host}:${port} 超时`));
    }, timeoutMilliseconds);
    socket.once('connect', () => {
      clearTimeout(timer);
      socket.end();
      resolve();
    });
    socket.once('error', (error) => {
      clearTimeout(timer);
      reject(error);
    });
  });
}

function parseSetCookie(response) {
  const values = response.headers['set-cookie'];
  check(Array.isArray(values) && values.length === 1, '响应应设置且仅设置一个 Set-Cookie');
  const header = values[0];
  const parts = header.split(';').map((part) => part.trim()).filter(Boolean);
  const equals = parts[0].indexOf('=');
  check(equals > 0, `Set-Cookie 格式非法：${header}`);
  const name = parts[0].slice(0, equals);
  const value = parts[0].slice(equals + 1);
  const attributes = new Map();
  for (const part of parts.slice(1)) {
    const separator = part.indexOf('=');
    if (separator < 0) {
      attributes.set(part.toLowerCase(), null);
    } else {
      attributes.set(part.slice(0, separator).toLowerCase(), part.slice(separator + 1));
    }
  }
  return { header, name, value, attributes };
}

function assertRefreshCookie(response, label, options = {}) {
  const cookie = parseSetCookie(response);
  check(cookie.name === REFRESH_COOKIE_NAME, `${label} Cookie 名为 ${REFRESH_COOKIE_NAME}，实际 ${cookie.name}`);
  check(cookie.attributes.has('httponly'), `${label} Cookie 缺少 HttpOnly：${cookie.header}`);
  check(cookie.attributes.has('secure'), `${label} Cookie 缺少 Secure：${cookie.header}`);
  check(
    (cookie.attributes.get('samesite') ?? '').toLowerCase() === 'lax',
    `${label} Cookie SameSite 应为 Lax：${cookie.header}`,
  );
  check(cookie.attributes.get('path') === COOKIE_PATH, `${label} Cookie Path 应为 ${COOKIE_PATH}`);
  check(!cookie.attributes.has('domain'), `${label} Cookie 不应设置 Domain`);
  if (options.clearing) {
    check(cookie.value === '', `${label} 应清除 Cookie 值`);
    check(cookie.attributes.get('max-age') === '0', `${label} 清除 Cookie 应带 Max-Age=0`);
  } else {
    check(cookie.value.length > 0, `${label} Cookie 值不应为空`);
    const maxAge = Number(cookie.attributes.get('max-age'));
    check(Number.isFinite(maxAge) && maxAge > 0, `${label} Cookie 应带正数 Max-Age`);
    if (options.previousValue !== undefined) {
      check(cookie.value !== options.previousValue, `${label} 应轮换出不同的 Cookie 值`);
    }
  }
  return cookie;
}

function assertSessionGrant(response, label, expectedUsername) {
  let grant;
  try {
    grant = JSON.parse(response.body);
  } catch {
    throw new Error(`断言失败：${label} 响应体不是 JSON：${response.body.slice(0, 200)}`);
  }
  check(typeof grant.accessToken === 'string' && grant.accessToken.split('.').length === 3, `${label} 缺少 accessToken`);
  check(grant.tokenType === 'Bearer', `${label} tokenType 应为 Bearer`);
  check(
    typeof grant.accessTokenExpiresAt === 'string' && !Number.isNaN(Date.parse(grant.accessTokenExpiresAt)),
    `${label} 缺少合法的 accessTokenExpiresAt`,
  );
  check(grant.account && typeof grant.account === 'object', `${label} 缺少 account`);
  check(grant.account.username === expectedUsername, `${label} account.username 应为引导管理员`);
  check(!Object.hasOwn(grant, 'refreshToken'), `${label} 响应体不应包含 refreshToken`);
  return grant;
}

async function assertStack(context) {
  const { certPem, httpsPort, postgresPort, adminUsername, adminPassword } = context;

  log('断言 HTTPS 入口健康检查 /health/live 与 /health/ready');
  for (const healthPath of ['/health/live', '/health/ready']) {
    const response = await httpsRequest({ port: httpsPort, requestPath: healthPath, certPem });
    check(response.status === 200, `${healthPath} 应返回 200，实际 ${response.status}`);
  }
  log('健康检查通过');

  const origin = `https://${ORIGIN_HOST}:${httpsPort}`;
  log('断言引导管理员登录返回 SessionGrant 并设置 refresh Cookie');
  const login = await httpsRequest({
    port: httpsPort,
    method: 'POST',
    requestPath: '/api/v1/auth/login',
    headers: { Origin: origin },
    body: JSON.stringify({ username: adminUsername, password: adminPassword }),
    certPem,
  });
  check(login.status === 200, `登录应返回 200，实际 ${login.status}：${login.body.slice(0, 200)}`);
  const loginCookie = assertRefreshCookie(login, '登录');
  assertSessionGrant(login, '登录', adminUsername);
  check(!login.body.includes(loginCookie.value), '登录响应体不应包含 refresh 令牌');

  log('断言 refresh 返回 200 并轮换 refresh Cookie');
  const refresh = await httpsRequest({
    port: httpsPort,
    method: 'POST',
    requestPath: '/api/v1/auth/refresh',
    headers: {
      Origin: origin,
      Cookie: `${REFRESH_COOKIE_NAME}=${loginCookie.value}`,
    },
    certPem,
  });
  check(refresh.status === 200, `refresh 应返回 200，实际 ${refresh.status}：${refresh.body.slice(0, 200)}`);
  const rotatedCookie = assertRefreshCookie(refresh, '刷新', { previousValue: loginCookie.value });
  assertSessionGrant(refresh, '刷新', adminUsername);

  log('断言 logout 返回 204 并清除 refresh Cookie');
  const logout = await httpsRequest({
    port: httpsPort,
    method: 'POST',
    requestPath: '/api/v1/auth/logout',
    headers: {
      Origin: origin,
      Cookie: `${REFRESH_COOKIE_NAME}=${rotatedCookie.value}`,
    },
    certPem,
  });
  check(logout.status === 204, `logout 应返回 204，实际 ${logout.status}：${logout.body.slice(0, 200)}`);
  assertRefreshCookie(logout, '登出', { clearing: true });

  log(`断言 PostgreSQL 回环发布端口 ${ORIGIN_HOST}:${postgresPort} 可连接`);
  await tcpConnect(ORIGIN_HOST, postgresPort);
}

async function main() {
  const startedAt = Date.now();
  let failure = null;
  try {
    await stack.preflight();
    const context = await stack.prepare();
    await stack.buildImages();
    await stack.startStack();
    await stack.waitForHealthy();
    await assertStack(context);
    log('全部断言通过');
  } catch (error) {
    failure = error;
    claimError(`失败：${error.message}`);
    try {
      await stack.dumpDiagnostics();
    } catch (diagnosticError) {
      claimError(`收集诊断信息失败：${diagnosticError.message}`);
    }
  } finally {
    const errors = await stack.cleanup();
    for (const error of errors) claimError(`清理错误：${error}`);
  }

  const elapsedSeconds = ((Date.now() - startedAt) / 1000).toFixed(1);
  if (failure) {
    console.error(`部署验收失败（耗时 ${elapsedSeconds} 秒）。`);
    process.exit(1);
  }
  if (stack.getCleanupErrors().length > 0) {
    console.error(`部署验收断言通过但清理未完成（耗时 ${elapsedSeconds} 秒）。`);
    process.exit(1);
  }
  log(`部署验收通过（耗时 ${elapsedSeconds} 秒），本次容器、网络、临时卷与临时文件已清理。`);
}

main().catch(async (error) => {
  claimError(`未预期错误：${error.stack ?? error.message}`);
  const errors = await stack.cleanup().catch(() => []);
  for (const message of errors) claimError(`清理错误：${message}`);
  process.exit(1);
});
