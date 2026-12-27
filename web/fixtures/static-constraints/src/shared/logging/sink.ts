// 合规：日志 sink 是 console 的唯一豁免位置。
export const writeSinkLine = (line: string): void => {
  console.log(line)
}
