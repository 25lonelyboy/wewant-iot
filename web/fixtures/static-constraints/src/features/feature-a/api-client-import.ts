// 故意违规：功能层直接导入 @wewant/api-client。
import { ApiProblemError } from '@wewant/api-client'

export const errorType = ApiProblemError
