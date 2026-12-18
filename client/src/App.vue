<script setup lang="ts">
import AppToastContainer from "@/components/ui/AppToastContainer.vue";
import AppConfirmContainer from "@/components/ui/AppConfirmContainer.vue";
</script>

<template>
  <router-view />
  <AppToastContainer />
  <AppConfirmContainer />
</template>
