<script setup lang="ts">
import { computed } from 'vue'
import { RouterView, useRoute } from 'vue-router'

import AppLayout from './layout/AppLayout.vue'

const route = useRoute()
const standalone = computed(() => route.meta.standalone === true)
const hasRoute = computed(() => route.matched.length > 0)
</script>

<template>
  <RouterView v-if="standalone" />
  <AppLayout v-else-if="hasRoute">
    <RouterView />
  </AppLayout>
</template>
