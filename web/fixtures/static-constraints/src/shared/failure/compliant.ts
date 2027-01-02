// 合规：失败呈现模块允许依赖共享层内部模块。
import { writeSinkLine } from '../logging/sink'

export const write = writeSinkLine
