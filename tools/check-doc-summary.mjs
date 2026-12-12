// 文档摘要格式门：<summary> 与 </summary> 必须独占一行，正文另起一行。
// 零依赖；RCS1253 依赖 GenerateDocumentationFile，本项目不开启，故以脚本拦截。
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const backendDir = join(repoRoot, 'backend');
const DOC_LINE = /^\s*\/\/\//;
const SUMMARY_TAG = /<summary>|<\/summary>/;
const LONE_TAG_LINE = /^\s*\/\/\/\s*(?:<summary>|<\/summary>)\s*$/;

function* sourceFiles(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    if (entry.name === 'bin' || entry.name === 'obj') continue;
    const path = join(directory, entry.name);
    if (entry.isDirectory()) yield* sourceFiles(path);
    else if (entry.name.endsWith('.cs')) yield path;
  }
}

const violations = [];
for (const path of sourceFiles(backendDir)) {
  readFileSync(path, 'utf8').split('\n').forEach((raw, index) => {
    const line = raw.replace(/\r$/, '');
    if (DOC_LINE.test(line) && SUMMARY_TAG.test(line) && !LONE_TAG_LINE.test(line)) {
      violations.push(`${path.slice(repoRoot.length + 1)}:${index + 1}`);
    }
  });
}

if (violations.length > 0) {
  console.error('文档摘要格式门未通过：<summary> 与 </summary> 必须独占一行。');
  violations.forEach((location) => console.error(location));
  process.exit(1);
}
console.log('文档摘要格式门通过。');
