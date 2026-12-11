// 内容门：文本卫生、Markdown 首行标题、本地相对链接、ADR 元数据。
// 零依赖；收集全部违规后一次性输出，退出码非零即未通过。
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { basename, dirname, isAbsolute, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const ADR_DIR = 'docs/adr/';
const ADR_NAME = /^(\d{4})-[a-z0-9]+(?:-[a-z0-9]+)*\.md$/;
const ADR_STATUS = /^(?:proposed|accepted|deprecated|superseded by ADR-\d{4})$/;
const CONFLICT_MARKER = /^(?:<{7}|={7}|>{7})(?:\s|$)/;
const INLINE_LINK = /\[[^\]]*\]\(\s*([^)\s]+)(?:\s+"[^"]*")?\s*\)/g;
const REFERENCE_LINK = /^\s{0,3}\[[^\]]+\]:\s*(\S+)/;
const FENCE = /^\s{0,3}(`{3,}|~{3,})/;

// NuGet 写出的锁文件缺末尾换行，在 Windows 上还写成 CRLF；Dependabot 同样重写这些文件，
// 而它跑不到仓库内的归一化命令，因此只对这两项豁免生成物，其余卫生项照查。
const isNuGetLockFile = (relPath) => basename(relPath) === 'packages.lock.json';

const violations = [];
const report = (path, line, message) => violations.push({ path, line, message });
const stripCr = (line) => (line.endsWith('\r') ? line.slice(0, -1) : line);

function listFiles() {
  try {
    const output = execFileSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard'], {
      cwd: repoRoot,
      encoding: 'buffer',
      maxBuffer: 256 * 1024 * 1024,
    });
    return output.toString('utf8').split('\0').filter(Boolean);
  } catch (error) {
    console.error(`无法列举仓库文件，需要在 git 工作区内运行：${error.message}`);
    process.exit(1);
  }
}

function readCrlfExceptions() {
  const file = join(repoRoot, '.gitattributes');
  if (!existsSync(file)) return [];
  const exceptions = [];
  readFileSync(file, 'utf8').split('\n').forEach((raw, index) => {
    const line = raw.trim();
    if (!line || line.startsWith('#')) return;
    const [pattern, ...attributes] = line.split(/\s+/);
    if (!attributes.includes('eol=crlf')) return;
    if (!/^\*\.[\w.-]+$/.test(pattern)) {
      report('.gitattributes', index + 1, `不支持的 eol=crlf 模式，仅支持 *.扩展名：${pattern}`);
      return;
    }
    const extension = pattern.slice(1);
    exceptions.push((path) => path.endsWith(extension));
  });
  return exceptions;
}

function checkHygiene(relPath, buffer, crlfExceptions) {
  if (buffer.length >= 3 && buffer[0] === 0xef && buffer[1] === 0xbb && buffer[2] === 0xbf) {
    report(relPath, 1, '含 UTF-8 BOM');
  }
  let content;
  try {
    content = new TextDecoder('utf-8', { fatal: true }).decode(buffer);
  } catch {
    report(relPath, 0, '不是合法的 UTF-8 文本');
    return null;
  }
  const eolExempt = isNuGetLockFile(relPath);
  const crlfAllowed = eolExempt || crlfExceptions.some((matches) => matches(relPath));
  const lines = content.split('\n');
  lines.forEach((line, index) => {
    const lineNumber = index + 1;
    const body = stripCr(line);
    if (line.endsWith('\r') && !crlfAllowed) report(relPath, lineNumber, '行尾为 CRLF');
    if (/[ \t]+$/.test(body)) report(relPath, lineNumber, '行尾有多余空白');
    if (CONFLICT_MARKER.test(body)) report(relPath, lineNumber, '含合并冲突标记');
  });
  if (!eolExempt && content.length > 0 && !content.endsWith('\n')) {
    report(relPath, lines.length, '文件末尾缺少换行');
  }
  return lines;
}

function parseFrontmatter(lines) {
  if (stripCr(lines[0] ?? '') !== '---') return null;
  let end = 1;
  while (end < lines.length && stripCr(lines[end]) !== '---') end += 1;
  if (end === lines.length) return { unclosed: true };
  const fields = new Map();
  for (let index = 1; index < end; index += 1) {
    const match = /^([A-Za-z][\w-]*):\s*(.*)$/.exec(stripCr(lines[index]));
    if (match) fields.set(match[1], { value: match[2].trim(), line: index + 1 });
  }
  return { end, fields };
}

function checkMarkdown(relPath, lines, frontmatter) {
  if (frontmatter?.unclosed) {
    report(relPath, 1, 'frontmatter 未闭合');
    return;
  }
  let index = frontmatter ? frontmatter.end + 1 : 0;
  while (index < lines.length && lines[index].trim() === '') index += 1;
  if (index === lines.length) {
    report(relPath, 1, '缺少标题');
    return;
  }
  if (!/^#{1,6}\s/.test(stripCr(lines[index]))) {
    report(relPath, index + 1, '首个内容行不是标题');
  }
}

function checkLinkTarget(relPath, lineNumber, target, baseDir) {
  if (target.startsWith('#') || target.startsWith('/') || /^[a-z][a-z0-9+.-]*:/i.test(target)) return;
  let path = target.split('#')[0].split('?')[0];
  if (!path) return;
  try {
    path = decodeURIComponent(path);
  } catch {
    // 保留原样，交由存在性检查判定
  }
  const absolute = resolve(baseDir, path);
  const inside = relative(repoRoot, absolute);
  if (inside.startsWith('..') || isAbsolute(inside)) {
    report(relPath, lineNumber, `链接指向仓库外：${target}`);
    return;
  }
  if (!existsSync(absolute)) report(relPath, lineNumber, `链接目标不存在：${target}`);
}

function checkLinks(relPath, lines) {
  const baseDir = dirname(join(repoRoot, relPath));
  let fence = null;
  lines.forEach((raw, index) => {
    const line = stripCr(raw);
    const fenceMatch = FENCE.exec(line);
    if (fenceMatch) {
      const marker = fenceMatch[1][0];
      if (fence === null) fence = marker;
      else if (marker === fence) fence = null;
      return;
    }
    if (fence !== null) return;
    const text = line.replace(/`[^`]*`/g, '');
    const targets = [];
    const reference = REFERENCE_LINK.exec(text);
    if (reference) targets.push(reference[1]);
    for (const match of text.matchAll(INLINE_LINK)) targets.push(match[1]);
    targets.forEach((target) => checkLinkTarget(relPath, index + 1, target, baseDir));
  });
}

function isValidDate(value) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const [year, month, day] = value.split('-').map(Number);
  const date = new Date(Date.UTC(year, month - 1, day));
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day;
}

function checkAdr(relPath, frontmatter, numbers) {
  const nameMatch = ADR_NAME.exec(relPath.slice(ADR_DIR.length));
  if (!nameMatch) {
    report(relPath, 0, '文件名不符合 NNNN-小写短横线.md');
  } else {
    const paths = numbers.get(nameMatch[1]) ?? [];
    paths.push(relPath);
    numbers.set(nameMatch[1], paths);
  }

  if (!frontmatter) {
    report(relPath, 1, '缺少 frontmatter（status、date）');
    return;
  }
  if (frontmatter.unclosed) return;
  const status = frontmatter.fields.get('status');
  if (!status) {
    report(relPath, 1, 'frontmatter 缺少 status');
  } else if (!ADR_STATUS.test(status.value)) {
    report(relPath, status.line, `status 必须是 proposed、accepted、deprecated 或 superseded by ADR-NNNN：${status.value}`);
  }
  const date = frontmatter.fields.get('date');
  if (!date) {
    report(relPath, 1, 'frontmatter 缺少 date');
  } else if (!isValidDate(date.value)) {
    report(relPath, date.line, `date 必须是 YYYY-MM-DD 的真实日期：${date.value}`);
  }
}

const files = listFiles();
const crlfExceptions = readCrlfExceptions();
const adrNumbers = new Map();
let checked = 0;

for (const relPath of files) {
  const absolute = join(repoRoot, relPath);
  if (!existsSync(absolute)) continue;
  const buffer = readFileSync(absolute);
  if (buffer.includes(0)) continue;
  checked += 1;
  const lines = checkHygiene(relPath, buffer, crlfExceptions);
  if (!lines || !relPath.endsWith('.md')) continue;
  const frontmatter = parseFrontmatter(lines);
  checkMarkdown(relPath, lines, frontmatter);
  checkLinks(relPath, lines);
  if (relPath.startsWith(ADR_DIR)) checkAdr(relPath, frontmatter, adrNumbers);
}

for (const [number, paths] of adrNumbers) {
  if (paths.length > 1) paths.forEach((path) => report(path, 0, `ADR 编号 ${number} 重复`));
}

violations.sort(
  (a, b) => a.path.localeCompare(b.path) || a.line - b.line || a.message.localeCompare(b.message),
);
if (violations.length > 0) {
  console.error(`内容门未通过，共 ${violations.length} 处违规：`);
  violations.forEach(({ path, line, message }) => {
    console.error(line > 0 ? `${path}:${line}: ${message}` : `${path}: ${message}`);
  });
  process.exit(1);
}
console.log(`内容门通过，检查 ${checked} 个文本文件。`);
