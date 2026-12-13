const TYPES = [
  'feat',
  'fix',
  'docs',
  'style',
  'refactor',
  'perf',
  'test',
  'build',
  'ci',
  'chore',
  'revert',
  'security',
];

const SCOPES = ['backend', 'web', 'gateway', 'api-client', 'docs', 'tools', 'ci', 'deps'];

const noTrailingPunctuation = ({ subject }) => {
  if (!subject) return [true, ''];
  return [!/[.。;；]$/.test(subject), '描述不能以句号或分号结尾'];
};

export default {
  extends: ['@commitlint/config-conventional'],
  plugins: [{ rules: { 'subject-no-trailing-punctuation': noTrailingPunctuation } }],
  rules: {
    'type-enum': [2, 'always', TYPES],
    'type-case': [2, 'always', 'lower-case'],
    'scope-enum': [2, 'always', SCOPES],
    'scope-case': [2, 'always', 'lower-case'],
    // 中文描述没有大小写，机器人生成的英文标题（dependabot 的 Bump …）也不该被拦；type 与 scope 仍强制小写。
    'subject-case': [0],
    'subject-min-length': [2, 'always', 4],
    'subject-max-length': [2, 'always', 72],
    'subject-no-trailing-punctuation': [2, 'always'],
    'body-leading-blank': [2, 'always'],
    'footer-leading-blank': [2, 'always'],
  },
};
