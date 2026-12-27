// 故意违规：通过 window.console 写日志。
export const log = (message: string): void => {
  window.console.log(message)
}
