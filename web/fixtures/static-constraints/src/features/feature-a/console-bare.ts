// 故意违规：直接调用 console 写日志。
export const log = (message: string): void => {
  console.log(message)
}
