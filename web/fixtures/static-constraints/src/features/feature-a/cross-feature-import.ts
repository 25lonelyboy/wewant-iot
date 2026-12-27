// 故意违规：feature-a 直接导入 feature-b。
import { targetValue } from '../feature-b/target'

export const borrowedValue = targetValue
