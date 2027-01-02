// 故意违规：失败呈现模块依赖 Vue 运行时。
import { ref } from 'vue'

export const state = ref(0)
