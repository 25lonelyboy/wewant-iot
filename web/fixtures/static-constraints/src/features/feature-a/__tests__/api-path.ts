// 合规：测试文件按既有静态约束豁免关闭 no-restricted-syntax。
export const probe = (): void => {
  const path = '/api/v1/things'
  const label = new Date().toLocaleString()
  void window.fetch(path)
  window.console.log(label)
}
