<script setup lang="ts">
import {
  BookOpen,
  Bot,
  CalendarDays,
  ChevronDown,
  ChevronUp,
  Droplets,
  Dumbbell,
  Flame,
  Info,
  Loader2,
  Lock,
  Plus,
  RefreshCw,
  Route,
  Search,
  Send,
  ShieldAlert,
  Sparkles,
  Trash2,
  UserCheck,
  Utensils,
} from 'lucide-vue-next'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { RouterLink } from 'vue-router'
import { UiAlert, UiBadge, UiButton, UiCard, UiInput } from '@/components/ui'
import { formatDateTimeVi, formatDateVi, formatTimeVi } from '@/platform/format'
import { ApiError } from '@/services/api'
import {
  listFoodItemsApi,
  resolveFoodImageUrl,
  type FoodItemDto,
} from '@/services/exerciseApi'
import {
  AI_DISCLOSURE_VI,
  AI_ESCALATION_HINT_VI,
  AI_MEDICAL_DISCLAIMER_VI,
  deleteIntakeApi,
  generateAiRoadmapApi,
  getAiRoadmapQuotaApi,
  getDailySummaryApi,
  getLatestAiRoadmapApi,
  getTodayVietnamDateIso,
  listAiChatMessagesApi,
  logIntakeApi,
  MEAL_TYPE_OPTIONS,
  sendAiChatMessageApi,
  updateTodayDayTypeApi,
  type AiChatMessageDto,
  type AiRoadmapDto,
  type AiRoadmapQuotaDto,
  type DailyNutritionSummaryDto,
  type MealType,
} from '@/services/nutritionApi'

type NutritionTab = 'daily' | 'ai-roadmap' | 'ai-assistant'

const TAB_ITEMS = [
  { id: 'daily', label: 'Dinh dưỡng hằng ngày', icon: Utensils },
  { id: 'ai-roadmap', label: 'Lộ trình AI', icon: Route },
  { id: 'ai-assistant', label: 'Trợ lý AI', icon: Bot },
] as const

const numberFormatter = new Intl.NumberFormat('vi-VN', {
  maximumFractionDigits: 1,
})

const integerFormatter = new Intl.NumberFormat('vi-VN', {
  maximumFractionDigits: 0,
})

const todayVietnam = getTodayVietnamDateIso()
const activeTab = ref<NutritionTab>('daily')
const selectedDate = ref<string>(todayVietnam)

const summary = ref<DailyNutritionSummaryDto | null>(null)
const isLoadingSummary = ref(false)
const isUpdatingDayType = ref(false)
const summaryError = ref('')
const feedbackMessage = ref('')
const sourcesExpanded = ref(false)

// Intake logger state
const mealType = ref<MealType>('Breakfast')
const foodSearch = ref('')
const foodOptions = ref<FoodItemDto[]>([])
const isLoadingFoods = ref(false)
const foodLoadError = ref('')
const selectedFoodId = ref('')
const servingsInput = ref('1')
const isLoggingIntake = ref(false)
const intakeError = ref('')
const deletingLogId = ref<string | null>(null)

// AI Roadmap state (Tab 2)
const ROADMAP_DAYS_OPTIONS = [3, 4, 5] as const
const selectedDaysPerWeek = ref<number>(3)
const roadmap = ref<AiRoadmapDto | null>(null)
const roadmapQuota = ref<AiRoadmapQuotaDto | null>(null)
const roadmapLoaded = ref(false)
const isLoadingRoadmap = ref(false)
const isGeneratingRoadmap = ref(false)
const roadmapError = ref('')
const roadmapFeedback = ref('')

// AI Chatbot RAG state (Tab 3 — BR-36, BR-37, BR-38)
const CHAT_PAGE_SIZE = 20
const CHAT_SUGGESTIONS = [
  'Giờ mở cửa phòng tập?',
  'Cách cài đặt ứng dụng PWA?',
  'Quy định hủy lịch PT trước 3 giờ?',
  'Quy trình bảo lưu gói tập?',
] as const

const chatMessages = ref<AiChatMessageDto[]>([])
const chatMatchedDocsByMessageId = ref<Record<number, string[]>>({})
const chatTier = ref<string>('Public')
const chatTierLabel = ref<string>('Kho công khai')
const chatHasMore = ref(false)
const chatNextBeforeId = ref<number | null>(null)
const chatLoaded = ref(false)
const isLoadingChat = ref(false)
const isLoadingOlderChat = ref(false)
const isSendingChat = ref(false)
const chatError = ref('')
const chatQuestion = ref('')
const chatScrollRef = ref<HTMLElement | null>(null)
const chatDisclaimerVi = ref<string>(AI_MEDICAL_DISCLAIMER_VI)
const chatDisclosureVi = ref<string>(AI_DISCLOSURE_VI)
const chatEscalationHintVi = ref<string>(AI_ESCALATION_HINT_VI)

const isPublicChatTier = computed<boolean>(() => chatTier.value !== 'Full')

const roadmapSourceBadgeLabel = computed<string>(() => {
  if (!roadmap.value) return ''
  if (roadmap.value.generatedSource === 'Gemini') {
    return 'Gemini AI'
  }
  return roadmap.value.isUnder18
    ? 'Lộ trình mẫu an toàn (<18 tuổi)'
    : 'Lộ trình mẫu theo TDEE'
})

const hasRoadmapMacros = computed<boolean>(
  () =>
    roadmap.value !== null &&
    !roadmap.value.isUnder18 &&
    roadmap.value.payload.targetKcal !== null,
)

let foodSearchTimer: ReturnType<typeof setTimeout> | null = null

const isViewingToday = computed<boolean>(() => selectedDate.value === todayVietnam)

const target = computed(() => summary.value?.target ?? null)

const isUnder18 = computed<boolean>(() => Boolean(target.value?.isUnder18))

const hasMacroTargets = computed<boolean>(
  () =>
    target.value !== null &&
    !target.value.isUnder18 &&
    target.value.targetKcal !== null,
)

const isSnackMeal = computed<boolean>(() => mealType.value === 'Snack')

const selectedFood = computed<FoodItemDto | null>(
  () => foodOptions.value.find((item) => item.id === selectedFoodId.value) ?? null,
)

const parsedServings = computed<number>(() => {
  const numeric = Number(servingsInput.value)
  return Number.isFinite(numeric) ? numeric : Number.NaN
})

const estimatedPreview = computed(() => {
  const food = selectedFood.value
  const s = parsedServings.value
  if (!food || !Number.isFinite(s) || s <= 0 || s > 20) {
    return null
  }
  return {
    kcal: Math.round(food.calories * s * 10) / 10,
    proteinG: Math.round(food.proteinG * s * 10) / 10,
    carbG: Math.round(food.carbG * s * 10) / 10,
    fatG: Math.round(food.fatG * s * 10) / 10,
  }
})

const macroCards = computed(() => {
  if (!summary.value || !target.value || !hasMacroTargets.value) {
    return []
  }
  const { totals, percentages } = summary.value
  const t = target.value
  return [
    {
      key: 'kcal',
      label: 'Năng lượng (Calo)',
      unit: 'kcal',
      actual: totals.totalKcal,
      target: t.targetKcal ?? 0,
      percent: percentages.kcalPercent ?? 0,
      barBase: 'bg-emerald-600',
    },
    {
      key: 'protein',
      label: 'Chất đạm (Protein)',
      unit: 'g',
      actual: totals.totalProteinG,
      target: t.proteinG ?? 0,
      percent: percentages.proteinPercent ?? 0,
      barBase: 'bg-sky-600',
    },
    {
      key: 'carb',
      label: 'Tinh bột (Carb)',
      unit: 'g',
      actual: totals.totalCarbG,
      target: t.carbG ?? 0,
      percent: percentages.carbPercent ?? 0,
      barBase: 'bg-amber-500',
    },
    {
      key: 'fat',
      label: 'Chất béo (Fat)',
      unit: 'g',
      actual: totals.totalFatG,
      target: t.fatG ?? 0,
      percent: percentages.fatPercent ?? 0,
      barBase: 'bg-violet-600',
    },
  ]
})

function formatDecimal(val: number): string {
  return numberFormatter.format(val)
}

function formatInt(val: number): string {
  return integerFormatter.format(Math.round(val))
}

function formatIsoDateVi(isoDate: string): string {
  const parts = isoDate.split('-')
  if (parts.length !== 3) {
    return formatDateVi(isoDate)
  }
  return `${parts[2]}/${parts[1]}/${parts[0]}`
}

function resolveErrorMessage(err: unknown, fallback: string): string {
  if (err instanceof ApiError) {
    return err.message
  }
  return fallback
}

function getProgressBarWidth(percent: number): string {
  const clamped = Math.max(0, Math.min(100, percent))
  return `${clamped}%`
}

function getProgressBarColor(percent: number, defaultClass: string): string {
  if (percent > 110) return 'bg-red-600'
  if (percent >= 95) return 'bg-amber-500'
  return defaultClass
}

async function loadSummary(): Promise<void> {
  isLoadingSummary.value = true
  summaryError.value = ''
  try {
    summary.value = await getDailySummaryApi(selectedDate.value)
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể tải dữ liệu dinh dưỡng hằng ngày. Vui lòng thử lại.',
    )
  } finally {
    isLoadingSummary.value = false
  }
}

async function loadFoods(): Promise<void> {
  isLoadingFoods.value = true
  foodLoadError.value = ''
  try {
    const items = await listFoodItemsApi({
      snackOnly: mealType.value === 'Snack',
      search: foodSearch.value.trim() || undefined,
    })
    foodOptions.value = items
    if (!items.some((item) => item.id === selectedFoodId.value)) {
      selectedFoodId.value = items[0]?.id ?? ''
    }
  } catch (err) {
    foodOptions.value = []
    selectedFoodId.value = ''
    foodLoadError.value = resolveErrorMessage(
      err,
      'Không thể tải danh mục thực phẩm. Vui lòng thử lại.',
    )
  } finally {
    isLoadingFoods.value = false
  }
}

function scheduleFoodSearch(): void {
  if (foodSearchTimer) {
    clearTimeout(foodSearchTimer)
  }
  foodSearchTimer = setTimeout(() => {
    void loadFoods()
  }, 250)
}

async function handleToggleDayType(isTrainingDay: boolean): Promise<void> {
  if (!isViewingToday.value || isUpdatingDayType.value) {
    return
  }
  if (target.value?.isTrainingDay === isTrainingDay) {
    return
  }

  isUpdatingDayType.value = true
  summaryError.value = ''
  feedbackMessage.value = ''
  try {
    await updateTodayDayTypeApi(isTrainingDay)
    feedbackMessage.value = isTrainingDay
      ? 'Đã chuyển hôm nay sang Ngày tập (+500 ml nước theo ACSM 2007).'
      : 'Đã chuyển hôm nay sang Ngày nghỉ (áp dụng mức nước nền EFSA 2010).'
    await loadSummary()
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể cập nhật loại ngày. Vui lòng thử lại.',
    )
  } finally {
    isUpdatingDayType.value = false
  }
}

function jumpToToday(): void {
  selectedDate.value = todayVietnam
}

async function handleLogIntake(): Promise<void> {
  intakeError.value = ''
  feedbackMessage.value = ''

  if (!selectedFoodId.value) {
    intakeError.value = 'Vui lòng chọn một món ăn từ danh sách.'
    return
  }

  const servings = parsedServings.value
  if (!Number.isFinite(servings) || servings <= 0 || servings > 20) {
    intakeError.value = 'Số khẩu phần phải lớn hơn 0 và không vượt quá 20.'
    return
  }

  isLoggingIntake.value = true
  try {
    const created = await logIntakeApi({
      logDate: selectedDate.value,
      mealType: mealType.value,
      foodItemId: selectedFoodId.value,
      servings,
    })
    feedbackMessage.value = `Đã ghi nhận "${created.foodName}" (${created.mealTypeLabel}) — ${formatDecimal(created.kcal)} kcal.`
    servingsInput.value = '1'
    await loadSummary()
  } catch (err) {
    intakeError.value = resolveErrorMessage(
      err,
      'Không thể ghi nhận bữa ăn. Vui lòng kiểm tra lại dữ liệu.',
    )
  } finally {
    isLoggingIntake.value = false
  }
}

async function handleDeleteLog(logId: string, foodName: string): Promise<void> {
  if (deletingLogId.value) {
    return
  }
  deletingLogId.value = logId
  summaryError.value = ''
  feedbackMessage.value = ''
  try {
    await deleteIntakeApi(logId)
    feedbackMessage.value = `Đã xóa món "${foodName}" khỏi nhật ký ngày ${formatIsoDateVi(selectedDate.value)}.`
    await loadSummary()
  } catch (err) {
    summaryError.value = resolveErrorMessage(
      err,
      'Không thể xóa bản ghi bữa ăn. Vui lòng thử lại.',
    )
  } finally {
    deletingLogId.value = null
  }
}

async function loadRoadmapData(): Promise<void> {
  isLoadingRoadmap.value = true
  roadmapError.value = ''
  try {
    const [latest, quota] = await Promise.all([
      getLatestAiRoadmapApi(),
      getAiRoadmapQuotaApi(),
    ])
    roadmap.value = latest
    roadmapQuota.value = quota
    if (latest && (latest.daysPerWeek === 3 || latest.daysPerWeek === 4 || latest.daysPerWeek === 5)) {
      selectedDaysPerWeek.value = latest.daysPerWeek
    }
    roadmapLoaded.value = true
  } catch (err) {
    roadmapError.value = resolveErrorMessage(
      err,
      'Không thể tải thông tin lộ trình AI. Vui lòng thử lại.',
    )
  } finally {
    isLoadingRoadmap.value = false
  }
}

async function handleGenerateRoadmap(): Promise<void> {
  if (isGeneratingRoadmap.value) {
    return
  }
  isGeneratingRoadmap.value = true
  roadmapError.value = ''
  roadmapFeedback.value = ''
  try {
    const created = await generateAiRoadmapApi(selectedDaysPerWeek.value)
    roadmap.value = created
    roadmapFeedback.value =
      created.generatedSource === 'Gemini'
        ? 'Đã tạo lộ trình AI mới thành công từ Gemini AI (đã hậu kiểm 100% bài tập an toàn).'
        : 'Đã tạo lộ trình mẫu an toàn thành công (chế độ dự phòng khi Gemini chưa sẵn sàng hoặc đang bận).'
    roadmapQuota.value = await getAiRoadmapQuotaApi()
  } catch (err) {
    roadmapError.value = resolveErrorMessage(
      err,
      'Không thể tạo lộ trình AI lúc này. Vui lòng thử lại sau.',
    )
  } finally {
    isGeneratingRoadmap.value = false
  }
}

async function loadChatHistory(): Promise<void> {
  isLoadingChat.value = true
  chatError.value = ''
  try {
    const history = await listAiChatMessagesApi({ limit: CHAT_PAGE_SIZE })
    chatMessages.value = history.items
    chatHasMore.value = history.hasMore
    chatNextBeforeId.value = history.nextBeforeId
    chatTier.value = history.tier
    chatTierLabel.value = history.tierLabel
    chatLoaded.value = true
    await nextTick()
    scrollChatToBottom()
  } catch (err) {
    chatError.value = resolveErrorMessage(
      err,
      'Không thể tải lịch sử trò chuyện AI. Vui lòng thử lại.',
    )
  } finally {
    isLoadingChat.value = false
  }
}

async function loadOlderChatMessages(): Promise<void> {
  if (!chatHasMore.value || !chatNextBeforeId.value || isLoadingOlderChat.value) {
    return
  }
  const el = chatScrollRef.value
  const prevHeight = el?.scrollHeight ?? 0

  isLoadingOlderChat.value = true
  chatError.value = ''
  try {
    const history = await listAiChatMessagesApi({
      beforeId: chatNextBeforeId.value,
      limit: CHAT_PAGE_SIZE,
    })
    const existingIds = new Set(chatMessages.value.map((m) => m.id))
    const olderItems = history.items.filter((m) => !existingIds.has(m.id))
    chatMessages.value = [...olderItems, ...chatMessages.value]
    chatHasMore.value = history.hasMore
    chatNextBeforeId.value = history.nextBeforeId
    chatTier.value = history.tier
    chatTierLabel.value = history.tierLabel
    await nextTick()
    if (el) {
      el.scrollTop += el.scrollHeight - prevHeight
    }
  } catch (err) {
    chatError.value = resolveErrorMessage(
      err,
      'Không thể tải thêm tin nhắn cũ. Vui lòng thử lại.',
    )
  } finally {
    isLoadingOlderChat.value = false
  }
}

async function handleSendChat(presetQuestion?: string): Promise<void> {
  const question = (presetQuestion ?? chatQuestion.value).trim()
  if (!question || isSendingChat.value) {
    return
  }

  chatError.value = ''
  isSendingChat.value = true
  if (!presetQuestion) {
    chatQuestion.value = ''
  }

  try {
    const reply = await sendAiChatMessageApi(question)
    chatTier.value = reply.tier
    chatTierLabel.value = reply.tierLabel
    chatDisclaimerVi.value = reply.disclaimerVi
    chatDisclosureVi.value = reply.aiDisclosureVi
    chatEscalationHintVi.value = reply.escalationHintVi

    chatMessages.value = [...chatMessages.value, reply.userMessage, reply.assistantMessage]
    if (reply.matchedDocTitles.length > 0) {
      chatMatchedDocsByMessageId.value = {
        ...chatMatchedDocsByMessageId.value,
        [reply.assistantMessage.id]: reply.matchedDocTitles,
      }
    }
    await nextTick()
    scrollChatToBottom()
  } catch (err) {
    if (!presetQuestion) {
      chatQuestion.value = question
    }
    chatError.value = resolveErrorMessage(
      err,
      'Không thể gửi câu hỏi tới trợ lý AI lúc này. Vui lòng thử lại.',
    )
  } finally {
    isSendingChat.value = false
  }
}

function scrollChatToBottom(): void {
  const el = chatScrollRef.value
  if (el) {
    el.scrollTop = el.scrollHeight
  }
}

function getMatchedDocTitles(messageId: number): string[] {
  return chatMatchedDocsByMessageId.value[messageId] ?? []
}

watch(activeTab, (tab) => {
  if (tab === 'ai-roadmap' && !roadmapLoaded.value && !isLoadingRoadmap.value) {
    void loadRoadmapData()
  }
  if (tab === 'ai-assistant' && !chatLoaded.value && !isLoadingChat.value) {
    void loadChatHistory()
  }
})

watch(selectedDate, (nextDate) => {
  if (!nextDate) {
    return
  }
  feedbackMessage.value = ''
  intakeError.value = ''
  void loadSummary()
})

watch(mealType, () => {
  intakeError.value = ''
  selectedFoodId.value = ''
  void loadFoods()
})

watch(foodSearch, () => {
  scheduleFoodSearch()
})

onMounted(() => {
  void loadSummary()
  void loadFoods()
})

onBeforeUnmount(() => {
  if (foodSearchTimer) {
    clearTimeout(foodSearchTimer)
  }
})
</script>

<template>
  <div class="space-y-5">
    <!-- Tabs -->
    <div
      class="grid grid-cols-3 gap-1.5 rounded-2xl border border-slate-200 bg-white p-1.5 shadow-xs"
      role="tablist"
      aria-label="Chức năng AI và Dinh dưỡng"
    >
      <button
        v-for="tab in TAB_ITEMS"
        :key="tab.id"
        type="button"
        role="tab"
        :aria-selected="activeTab === tab.id"
        :class="[
          'flex min-h-11 cursor-pointer flex-col items-center justify-center gap-1 rounded-xl px-2 py-2 text-center text-[11px] font-semibold leading-tight transition-colors sm:flex-row sm:gap-1.5 sm:text-xs',
          activeTab === tab.id
            ? 'bg-emerald-600 text-white shadow-xs'
            : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900',
        ]"
        @click="activeTab = tab.id"
      >
        <component :is="tab.icon" class="h-4 w-4 shrink-0" aria-hidden="true" />
        <span>{{ tab.label }}</span>
      </button>
    </div>

    <!-- TAB 1: DINH DƯỠNG HẰNG NGÀY -->
    <div v-if="activeTab === 'daily'" class="space-y-4">
      <!-- Date bar -->
      <UiCard>
        <div class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
          <div class="flex-1 space-y-1.5">
            <label
              for="nutrition-date"
              class="flex items-center gap-1.5 text-sm font-semibold text-slate-800"
            >
              <CalendarDays class="h-4 w-4 text-emerald-600" aria-hidden="true" />
              <span>Ngày theo dõi (giờ Việt Nam)</span>
            </label>
            <input
              id="nutrition-date"
              v-model="selectedDate"
              type="date"
              :max="todayVietnam"
              class="h-11 w-full rounded-xl border border-slate-300 bg-white px-3 text-sm text-slate-900 focus:border-emerald-600 focus:outline-none focus:ring-2 focus:ring-emerald-600/20"
            />
          </div>

          <div class="flex items-center gap-2">
            <UiButton
              variant="outline"
              size="default"
              :disabled="isViewingToday || isLoadingSummary"
              @click="jumpToToday"
            >
              Hôm nay
            </UiButton>
            <UiButton
              variant="outline"
              size="icon"
              aria-label="Tải lại dữ liệu dinh dưỡng"
              :disabled="isLoadingSummary"
              @click="loadSummary"
            >
              <RefreshCw
                :class="['h-4 w-4', isLoadingSummary ? 'animate-spin' : '']"
                aria-hidden="true"
              />
            </UiButton>
          </div>
        </div>
      </UiCard>

      <UiAlert v-if="summaryError" variant="destructive" title="Không thể tải hoặc cập nhật">
        {{ summaryError }}
      </UiAlert>

      <UiAlert v-if="feedbackMessage" variant="success">
        {{ feedbackMessage }}
      </UiAlert>

      <!-- Loading state -->
      <UiCard v-if="isLoadingSummary && !summary">
        <div class="flex items-center justify-center gap-2 py-8 text-sm text-slate-600">
          <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
          <span>Đang tải định mức và nhật ký dinh dưỡng...</span>
        </div>
      </UiCard>

      <template v-else-if="summary">
        <!-- Profile incomplete alert -->
        <UiAlert
          v-if="!summary.isProfileComplete"
          variant="warning"
          title="Chưa đủ thông tin thể trạng"
        >
          <p>
            {{
              summary.promptMessageVi ??
              'Vui lòng cập nhật chiều cao và cân nặng trong hồ sơ cá nhân để hệ thống tự động tính mục tiêu dinh dưỡng hằng ngày.'
            }}
          </p>
          <div class="mt-3">
            <UiButton as-child size="sm">
              <RouterLink to="/member/profile">Cập nhật hồ sơ thể trạng</RouterLink>
            </UiButton>
          </div>
        </UiAlert>

        <!-- Target card: Day-type toggle + Snapshot metadata -->
        <UiCard v-if="target">
          <template #header>
            <div class="flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 class="text-base font-bold text-slate-900">
                  Mục tiêu ngày {{ formatIsoDateVi(target.targetDate) }}
                </h2>
                <p class="mt-0.5 text-xs text-slate-500">
                  Mục tiêu bản chụp: {{ target.goalSnapshotLabel }} · PAL {{ target.pal }} ·
                  Phiên bản {{ target.formulaVersion }}
                </p>
              </div>
              <div class="flex flex-wrap items-center gap-1.5">
                <UiBadge :variant="target.isTrainingDay ? 'success' : 'secondary'">
                  {{ target.isTrainingDay ? 'Ngày tập' : 'Ngày nghỉ' }}
                </UiBadge>
                <UiBadge v-if="!summary.isToday" variant="outline">
                  <Lock class="mr-1 h-3 w-3" aria-hidden="true" />
                  Bất biến (BR-23)
                </UiBadge>
                <UiBadge v-if="target.bmiAdjustedClampApplied" variant="warning">
                  Hiệu chỉnh BMI ≥ 30
                </UiBadge>
              </div>
            </div>
          </template>

          <div class="space-y-4">
            <!-- Day Type Toggle -->
            <div class="space-y-2">
              <div class="flex items-center justify-between gap-2">
                <span class="text-sm font-semibold text-slate-800">Loại ngày luyện tập</span>
                <span v-if="!summary.isToday" class="text-xs text-slate-500">
                  Chỉ chỉnh được cho hôm nay
                </span>
              </div>
              <div class="grid grid-cols-2 gap-2">
                <button
                  type="button"
                  :disabled="!summary.isToday || isUpdatingDayType"
                  :class="[
                    'flex min-h-12 cursor-pointer items-center justify-center gap-2 rounded-xl border px-3 py-2.5 text-sm font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-60',
                    target.isTrainingDay
                      ? 'border-emerald-600 bg-emerald-600 text-white'
                      : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50',
                  ]"
                  @click="handleToggleDayType(true)"
                >
                  <Flame class="h-4 w-4 shrink-0" aria-hidden="true" />
                  <span>Ngày tập (+500 ml)</span>
                </button>
                <button
                  type="button"
                  :disabled="!summary.isToday || isUpdatingDayType"
                  :class="[
                    'flex min-h-12 cursor-pointer items-center justify-center gap-2 rounded-xl border px-3 py-2.5 text-sm font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-60',
                    !target.isTrainingDay
                      ? 'border-slate-900 bg-slate-900 text-white'
                      : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50',
                  ]"
                  @click="handleToggleDayType(false)"
                >
                  <Droplets class="h-4 w-4 shrink-0" aria-hidden="true" />
                  <span>Ngày nghỉ</span>
                </button>
              </div>
              <p v-if="!summary.isToday" class="text-xs text-slate-500">
                Bản chụp mục tiêu của các ngày trước là bất biến theo quy định BR-23 và không bị ghi đè khi bạn đổi mục tiêu hồ sơ.
              </p>
            </div>

            <!-- BR-06 Under-18 safeguard: hide Calo/Macro bars and show clear medical guidance -->
            <UiAlert
              v-if="isUnder18"
              variant="warning"
              title="Bảo vệ hội viên dưới 18 tuổi (BR-06)"
            >
              <template #icon>
                <ShieldAlert class="mt-0.5 h-5 w-5 shrink-0 text-amber-700" aria-hidden="true" />
              </template>
              <p>{{ target.guidanceVi }}</p>
            </UiAlert>

            <!-- Adult missing DOB/Gender warning -->
            <UiAlert
              v-else-if="!hasMacroTargets"
              variant="info"
              title="Cần bổ sung ngày sinh hoặc giới tính"
            >
              <p>{{ target.guidanceVi }}</p>
              <div class="mt-3">
                <UiButton as-child size="sm" variant="outline">
                  <RouterLink to="/member/profile">Mở hồ sơ cá nhân</RouterLink>
                </UiButton>
              </div>
            </UiAlert>

            <!-- Macro Progress Bars (Adult with valid target only!) -->
            <div v-if="hasMacroTargets" class="space-y-3">
              <div
                v-for="item in macroCards"
                :key="item.key"
                class="space-y-1.5 rounded-xl border border-slate-100 bg-slate-50/70 p-3"
              >
                <div class="flex items-center justify-between gap-2 text-sm">
                  <span class="font-semibold text-slate-800">{{ item.label }}</span>
                  <span class="font-medium text-slate-700">
                    {{ formatDecimal(item.actual) }} / {{ formatInt(item.target) }} {{ item.unit }}
                    <span class="ml-1 text-xs font-semibold text-slate-500">
                      ({{ formatDecimal(item.percent) }}%)
                    </span>
                  </span>
                </div>
                <div
                  class="h-2.5 w-full overflow-hidden rounded-full bg-slate-200"
                  role="progressbar"
                  :aria-label="item.label"
                  :aria-valuenow="Math.round(item.percent)"
                  aria-valuemin="0"
                  aria-valuemax="100"
                >
                  <div
                    :class="[
                      'h-full rounded-full transition-all duration-300',
                      getProgressBarColor(item.percent, item.barBase),
                    ]"
                    :style="{ width: getProgressBarWidth(item.percent) }"
                  />
                </div>
              </div>
            </div>

            <!-- Water target (shown for ALL users including under-18) -->
            <div class="rounded-xl border border-sky-200 bg-sky-50/70 p-3.5">
              <div class="flex items-center justify-between gap-2">
                <div class="flex items-center gap-2 text-sm font-semibold text-sky-900">
                  <Droplets class="h-4 w-4 text-sky-600" aria-hidden="true" />
                  <span>Nước uống khuyến nghị</span>
                </div>
                <span class="text-base font-bold text-sky-900">
                  {{ formatInt(target.waterMl) }} ml
                </span>
              </div>
              <p class="mt-1 text-xs leading-relaxed text-sky-800">
                {{
                  target.isTrainingDay
                    ? 'Bao gồm lượng nước nền (EFSA 2010) và +500 ml bù nước ngày tập (ACSM 2007).'
                    : 'Áp dụng mức nước nền hằng ngày theo EFSA (2010).'
                }}
              </p>
            </div>

            <!-- Adult guidance note -->
            <div
              v-if="hasMacroTargets"
              class="flex items-start gap-2 rounded-xl border border-slate-200 bg-white p-3 text-xs leading-relaxed text-slate-600"
            >
              <Info class="mt-0.5 h-4 w-4 shrink-0 text-emerald-600" aria-hidden="true" />
              <p>{{ target.guidanceVi }}</p>
            </div>

            <!-- WHO 2020 Weekly activity note -->
            <div class="rounded-xl border border-emerald-200 bg-emerald-50/60 p-3 text-xs leading-relaxed text-emerald-900">
              <span class="font-semibold">Khung vận động WHO (2020):</span>
              {{ target.weeklyActivityNoteVi }}
            </div>
          </div>

          <!-- Expandable 9 Scientific Sources (TBD-06) -->
          <template #footer>
            <div class="space-y-3">
              <button
                type="button"
                class="flex min-h-10 w-full cursor-pointer items-center justify-between gap-2 rounded-lg text-left text-sm font-semibold text-slate-800 hover:text-emerald-700"
                :aria-expanded="sourcesExpanded"
                @click="sourcesExpanded = !sourcesExpanded"
              >
                <span class="flex items-center gap-2">
                  <BookOpen class="h-4 w-4 text-emerald-600" aria-hidden="true" />
                  <span>9 nguồn chuẩn khoa học (TBD-06)</span>
                </span>
                <ChevronUp v-if="sourcesExpanded" class="h-4 w-4 shrink-0" aria-hidden="true" />
                <ChevronDown v-else class="h-4 w-4 shrink-0" aria-hidden="true" />
              </button>

              <ol v-if="sourcesExpanded" class="space-y-2 pt-1">
                <li
                  v-for="source in target.sources"
                  :key="source.code"
                  class="rounded-xl border border-slate-200 bg-slate-50 px-3 py-2.5 text-xs"
                >
                  <p class="font-semibold text-slate-900">
                    {{ source.order }}. {{ source.title }}
                  </p>
                  <p class="mt-0.5 leading-relaxed text-slate-600">{{ source.reference }}</p>
                  <p class="mt-1 font-mono text-[10px] text-slate-400">{{ source.code }}</p>
                </li>
              </ol>
            </div>
          </template>
        </UiCard>

        <!-- Intake Logger Form -->
        <UiCard>
          <template #header>
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h2 class="flex items-center gap-2 text-base font-bold text-slate-900">
                <Plus class="h-4 w-4 text-emerald-600" aria-hidden="true" />
                <span>Ghi nhận bữa ăn</span>
              </h2>
              <UiBadge v-if="isSnackMeal" variant="warning">
                Chỉ hiển thị món phụ sẵn có (BR-23)
              </UiBadge>
            </div>
          </template>

          <form class="space-y-4" @submit.prevent="handleLogIntake">
            <!-- Meal Type Selector -->
            <div class="space-y-1.5">
              <span class="text-sm font-semibold text-slate-800">Loại bữa ăn</span>
              <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
                <button
                  v-for="opt in MEAL_TYPE_OPTIONS"
                  :key="opt.value"
                  type="button"
                  :class="[
                    'min-h-11 cursor-pointer rounded-xl border px-3 py-2 text-sm font-semibold transition-colors',
                    mealType === opt.value
                      ? 'border-emerald-600 bg-emerald-600 text-white'
                      : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50',
                  ]"
                  @click="mealType = opt.value"
                >
                  {{ opt.label }}
                </button>
              </div>
            </div>

            <!-- Food search -->
            <div class="space-y-1.5">
              <label
                for="food-search"
                class="flex items-center gap-1.5 text-sm font-semibold text-slate-800"
              >
                <Search class="h-4 w-4 text-slate-500" aria-hidden="true" />
                <span>Tìm món ăn</span>
              </label>
              <UiInput
                id="food-search"
                v-model="foodSearch"
                type="search"
                :placeholder="
                  isSnackMeal
                    ? 'Tìm trong danh sách món phụ (ví dụ: sữa chua, chuối...)'
                    : 'Tìm theo tên món ăn (ví dụ: phở, cơm gà, trứng...)'
                "
              />
            </div>

            <UiAlert v-if="foodLoadError" variant="destructive">
              {{ foodLoadError }}
            </UiAlert>

            <!-- Food Select -->
            <div class="space-y-1.5">
              <label for="food-select" class="text-sm font-semibold text-slate-800">
                Chọn thực phẩm
              </label>
              <div
                v-if="isLoadingFoods"
                class="flex h-11 items-center gap-2 rounded-xl border border-slate-200 bg-slate-50 px-3 text-sm text-slate-500"
              >
                <Loader2 class="h-4 w-4 animate-spin text-emerald-600" aria-hidden="true" />
                <span>Đang tải danh sách thực phẩm...</span>
              </div>
              <select
                v-else
                id="food-select"
                v-model="selectedFoodId"
                class="h-11 w-full rounded-xl border border-slate-300 bg-white px-3 text-sm text-slate-900 focus:border-emerald-600 focus:outline-none focus:ring-2 focus:ring-emerald-600/20"
                :disabled="foodOptions.length === 0"
              >
                <option v-if="foodOptions.length === 0" value="">
                  {{
                    isSnackMeal
                      ? 'Không có món phụ phù hợp trong danh mục'
                      : 'Không tìm thấy thực phẩm phù hợp'
                  }}
                </option>
                <option
                  v-for="food in foodOptions"
                  :key="food.id"
                  :value="food.id"
                >
                  {{ food.name }} — {{ formatDecimal(food.calories) }} kcal / {{ food.servingUnit }}
                </option>
              </select>
            </div>

            <!-- Servings -->
            <div class="space-y-1.5">
              <label for="food-servings" class="text-sm font-semibold text-slate-800">
                Số khẩu phần (tối đa 20)
              </label>
              <UiInput
                id="food-servings"
                v-model="servingsInput"
                type="number"
                inputmode="decimal"
                min="0.1"
                max="20"
                step="0.5"
                placeholder="1"
              />
            </div>

            <!-- Estimated Macro Preview -->
            <div
              v-if="estimatedPreview && selectedFood"
              class="flex items-center gap-3 rounded-xl border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs text-slate-700"
            >
              <img
                v-if="resolveFoodImageUrl(selectedFood.code, selectedFood.imageUrl)"
                :src="resolveFoodImageUrl(selectedFood.code, selectedFood.imageUrl)!"
                :alt="selectedFood.name"
                loading="lazy"
                decoding="async"
                class="h-12 w-12 shrink-0 rounded-xl border border-slate-200 object-cover"
              />
              <div class="min-w-0">
                <p class="font-semibold text-slate-900">
                  Ước tính cho {{ servingsInput }} × {{ selectedFood.servingUnit }}:
                  {{ formatDecimal(estimatedPreview.kcal) }} kcal
                </p>
                <p class="mt-0.5 text-slate-600">
                  Đạm: {{ formatDecimal(estimatedPreview.proteinG) }} g ·
                  Tinh bột: {{ formatDecimal(estimatedPreview.carbG) }} g ·
                  Béo: {{ formatDecimal(estimatedPreview.fatG) }} g
                  <span class="ml-1 text-slate-400">(máy chủ sẽ tính toán chính thức)</span>
                </p>
              </div>
            </div>

            <UiAlert v-if="intakeError" variant="destructive">
              {{ intakeError }}
            </UiAlert>

            <UiButton
              type="submit"
              size="mobile"
              class="w-full"
              :disabled="isLoggingIntake || isLoadingFoods || !selectedFoodId"
            >
              <Loader2 v-if="isLoggingIntake" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Plus v-else class="h-4 w-4" aria-hidden="true" />
              <span>{{ isLoggingIntake ? 'Đang lưu...' : 'Thêm vào nhật ký' }}</span>
            </UiButton>
          </form>
        </UiCard>

        <!-- Daily Intake Log List -->
        <UiCard>
          <template #header>
            <div class="flex flex-wrap items-center justify-between gap-2">
              <h2 class="text-base font-bold text-slate-900">
                Nhật ký bữa ăn ({{ summary.intakeLogs.length }} món)
              </h2>
              <span class="text-xs font-semibold text-emerald-700">
                Tổng: {{ formatDecimal(summary.totals.totalKcal) }} kcal
              </span>
            </div>
            <p class="mt-1 text-xs text-slate-500">
              Đạm {{ formatDecimal(summary.totals.totalProteinG) }} g ·
              Tinh bột {{ formatDecimal(summary.totals.totalCarbG) }} g ·
              Béo {{ formatDecimal(summary.totals.totalFatG) }} g
            </p>
          </template>

          <div
            v-if="summary.intakeLogs.length === 0"
            class="rounded-xl border border-dashed border-slate-300 bg-slate-50 px-4 py-8 text-center text-sm text-slate-500"
          >
            Chưa có bữa ăn nào được ghi nhận cho ngày {{ formatIsoDateVi(summary.date) }}.
          </div>

          <ul v-else class="divide-y divide-slate-100">
            <li
              v-for="log in summary.intakeLogs"
              :key="log.id"
              class="flex items-start justify-between gap-3 py-3 first:pt-0 last:pb-0"
            >
              <div class="flex min-w-0 flex-1 items-start gap-3">
                <img
                  v-if="resolveFoodImageUrl(log.foodCode, log.foodImageUrl)"
                  :src="resolveFoodImageUrl(log.foodCode, log.foodImageUrl)!"
                  :alt="log.foodName"
                  loading="lazy"
                  decoding="async"
                  class="h-12 w-12 shrink-0 rounded-xl border border-slate-200 object-cover"
                />
                <div class="min-w-0 flex-1 space-y-1">
                  <div class="flex flex-wrap items-center gap-1.5">
                    <UiBadge :variant="log.mealType === 'Snack' ? 'warning' : 'secondary'">
                      {{ log.mealTypeLabel }}
                    </UiBadge>
                    <span class="truncate text-sm font-semibold text-slate-900">
                      {{ log.foodName }}
                    </span>
                  </div>
                  <p class="text-xs text-slate-600">
                    {{ formatDecimal(log.servings) }} × {{ log.servingUnit }} ·
                    <span class="font-semibold text-slate-800">{{ formatDecimal(log.kcal) }} kcal</span>
                    · Đạm {{ formatDecimal(log.proteinG) }}g · Carb {{ formatDecimal(log.carbG) }}g · Béo {{ formatDecimal(log.fatG) }}g
                  </p>
                  <p class="text-[11px] text-slate-400">
                    Ghi lúc {{ formatTimeVi(log.loggedAt) }}
                  </p>
                </div>
              </div>
              <UiButton
                variant="ghost"
                size="icon"
                class="shrink-0 text-red-600 hover:bg-red-50 hover:text-red-700"
                :aria-label="`Xóa món ${log.foodName}`"
                :disabled="deletingLogId === log.id"
                @click="handleDeleteLog(log.id, log.foodName)"
              >
                <Loader2
                  v-if="deletingLogId === log.id"
                  class="h-4 w-4 animate-spin"
                  aria-hidden="true"
                />
                <Trash2 v-else class="h-4 w-4" aria-hidden="true" />
              </UiButton>
            </li>
          </ul>
        </UiCard>
      </template>
    </div>

    <!-- TAB 2: LỘ TRÌNH AI (BR-01, BR-02, BR-05, BR-06, BR-37, TBD-04) -->
    <div v-else-if="activeTab === 'ai-roadmap'" class="space-y-4">
      <!-- Permanent fixed compliance banner (BR-37) -->
      <div
        class="space-y-2.5 rounded-2xl border border-amber-300 bg-amber-50 p-4 text-sm text-amber-950"
        role="note"
        aria-label="Thông báo tuân thủ AI và miễn trừ trách nhiệm y khoa"
      >
        <div class="flex flex-wrap items-center gap-2">
          <UiBadge variant="warning">
            <Sparkles class="h-3.5 w-3.5" aria-hidden="true" />
            <span>Nội dung tạo bởi AI</span>
          </UiBadge>
          <span class="text-xs font-bold uppercase tracking-wide text-amber-900">
            Miễn trừ trách nhiệm y khoa
          </span>
        </div>
        <p class="text-xs leading-relaxed text-amber-900">
          {{ roadmap?.aiDisclosureVi ?? AI_DISCLOSURE_VI }}
          {{ roadmap?.disclaimerVi ?? AI_MEDICAL_DISCLAIMER_VI }}
        </p>
        <p class="text-xs leading-relaxed text-amber-900">
          {{ roadmap?.escalationHintVi ?? AI_ESCALATION_HINT_VI }}
          <strong>Lộ trình AI chỉ mang tính tham khảo và không ghi đè giáo án PT (BR-05).</strong>
        </p>
        <div class="pt-1">
          <UiButton as-child variant="outline" size="sm" class="border-amber-400 bg-white text-amber-950 hover:bg-amber-100">
            <RouterLink to="/member/chat">
              <UserCheck class="h-4 w-4 text-amber-800" aria-hidden="true" />
              <span>Chuyển sang PT / Hỗ trợ con người</span>
            </RouterLink>
          </UiButton>
        </div>
      </div>

      <!-- Generator Controls -->
      <UiCard>
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-base font-bold text-slate-900">Tạo lộ trình tập luyện &amp; dinh dưỡng AI</h2>
              <p class="mt-0.5 text-xs text-slate-500">
                Tự động loại trừ bài tập chấn thương &amp; máy bảo trì · Không gửi thông tin cá nhân (0% PII).
              </p>
            </div>
            <UiBadge v-if="roadmapQuota" :variant="roadmapQuota.remainingToday > 0 ? 'success' : 'destructive'">
              Còn {{ roadmapQuota.remainingToday }}/{{ roadmapQuota.dailyLimit }} lượt hôm nay
            </UiBadge>
          </div>
        </template>

        <div class="space-y-4">
          <div class="space-y-2">
            <span class="text-sm font-semibold text-slate-800">Số buổi tập mỗi tuần</span>
            <div class="grid grid-cols-3 gap-2">
              <button
                v-for="days in ROADMAP_DAYS_OPTIONS"
                :key="days"
                type="button"
                :disabled="isGeneratingRoadmap"
                :class="[
                  'min-h-12 cursor-pointer rounded-xl border px-3 py-2 text-sm font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-60',
                  selectedDaysPerWeek === days
                    ? 'border-emerald-600 bg-emerald-600 text-white'
                    : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50',
                ]"
                @click="selectedDaysPerWeek = days"
              >
                {{ days }} ngày/tuần
              </button>
            </div>
          </div>

          <div class="flex flex-col gap-2 sm:flex-row">
            <UiButton
              size="mobile"
              class="flex-1"
              :disabled="
                isGeneratingRoadmap ||
                isLoadingRoadmap ||
                (roadmapQuota !== null && roadmapQuota.remainingToday <= 0)
              "
              @click="handleGenerateRoadmap"
            >
              <Loader2 v-if="isGeneratingRoadmap" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Sparkles v-else class="h-4 w-4" aria-hidden="true" />
              <span>{{ isGeneratingRoadmap ? 'Đang tạo lộ trình an toàn...' : 'Tạo lộ trình AI' }}</span>
            </UiButton>
            <UiButton
              variant="outline"
              size="mobile"
              :disabled="isLoadingRoadmap || isGeneratingRoadmap"
              @click="loadRoadmapData"
            >
              <RefreshCw :class="['h-4 w-4', isLoadingRoadmap ? 'animate-spin' : '']" aria-hidden="true" />
              <span>Tải lại</span>
            </UiButton>
          </div>

          <UiAlert v-if="roadmapQuota && roadmapQuota.remainingToday <= 0" variant="warning">
            Bạn đã sử dụng hết {{ roadmapQuota.dailyLimit }} lượt tạo lộ trình AI hôm nay (TBD-04). Bạn vẫn có thể xem lại lộ trình đã lưu bên dưới hoặc quay lại vào ngày mai.
          </UiAlert>
        </div>
      </UiCard>

      <UiAlert v-if="roadmapError" variant="destructive" title="Lỗi lộ trình AI">
        {{ roadmapError }}
      </UiAlert>

      <UiAlert v-if="roadmapFeedback" variant="success">
        {{ roadmapFeedback }}
      </UiAlert>

      <!-- Loading state -->
      <UiCard v-if="isLoadingRoadmap && !roadmap">
        <div class="flex items-center justify-center gap-2 py-8 text-sm text-slate-600">
          <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
          <span>Đang tải lộ trình AI gần nhất...</span>
        </div>
      </UiCard>

      <!-- Empty state -->
      <UiCard v-else-if="!roadmap">
        <div class="space-y-2 py-6 text-center">
          <Route class="mx-auto h-8 w-8 text-slate-400" aria-hidden="true" />
          <p class="text-sm font-semibold text-slate-800">Chưa có lộ trình AI nào được lưu</p>
          <p class="mx-auto max-w-md text-xs leading-relaxed text-slate-500">
            Chọn số buổi tập từ 3 đến 5 ngày/tuần rồi nhấn <strong>Tạo lộ trình AI</strong> để nhận gợi ý tham khảo phù hợp với chấn thương và thiết bị sẵn sàng tại phòng tập.
          </p>
        </div>
      </UiCard>

      <!-- Saved Roadmap View -->
      <template v-else>
        <UiCard>
          <template #header>
            <div class="flex flex-wrap items-center justify-between gap-2">
              <div>
                <h3 class="text-base font-bold text-slate-900">
                  Lộ trình {{ roadmap.daysPerWeek }} buổi/tuần
                </h3>
                <p class="mt-0.5 text-xs text-slate-500">
                  Tạo lúc {{ formatDateTimeVi(roadmap.createdAt) }}
                </p>
              </div>
              <UiBadge :variant="roadmap.generatedSource === 'Gemini' ? 'success' : 'secondary'">
                {{ roadmapSourceBadgeLabel }}
              </UiBadge>
            </div>
          </template>

          <div class="space-y-3">
            <p class="text-sm leading-relaxed text-slate-700">
              {{ roadmap.payload.summary }}
            </p>

            <!-- BR-06 Under-18 safeguard: hide Calo/Macro targets -->
            <UiAlert
              v-if="roadmap.isUnder18"
              variant="warning"
              title="Bảo vệ hội viên dưới 18 tuổi (BR-06)"
            >
              Hệ thống đã ẩn toàn bộ mục tiêu Calo và Macro khỏi lộ trình AI. Hãy tham khảo phụ huynh hoặc chuyên gia dinh dưỡng nhi khoa để được tư vấn phù hợp.
            </UiAlert>

            <!-- Adult macro summary -->
            <div
              v-else-if="hasRoadmapMacros"
              class="grid grid-cols-2 gap-2 sm:grid-cols-4"
            >
              <div class="rounded-xl border border-emerald-200 bg-emerald-50 p-2.5 text-center">
                <p class="text-[11px] font-medium text-emerald-800">Mục tiêu Calo</p>
                <p class="text-sm font-bold text-emerald-950">
                  {{ formatInt(roadmap.payload.targetKcal ?? 0) }} kcal
                </p>
              </div>
              <div class="rounded-xl border border-sky-200 bg-sky-50 p-2.5 text-center">
                <p class="text-[11px] font-medium text-sky-800">Đạm (Protein)</p>
                <p class="text-sm font-bold text-sky-950">
                  {{ formatInt(roadmap.payload.proteinG ?? 0) }} g
                </p>
              </div>
              <div class="rounded-xl border border-amber-200 bg-amber-50 p-2.5 text-center">
                <p class="text-[11px] font-medium text-amber-800">Tinh bột (Carb)</p>
                <p class="text-sm font-bold text-amber-950">
                  {{ formatInt(roadmap.payload.carbG ?? 0) }} g
                </p>
              </div>
              <div class="rounded-xl border border-violet-200 bg-violet-50 p-2.5 text-center">
                <p class="text-[11px] font-medium text-violet-800">Chất béo (Fat)</p>
                <p class="text-sm font-bold text-violet-950">
                  {{ formatInt(roadmap.payload.fatG ?? 0) }} g
                </p>
              </div>
            </div>

            <UiAlert v-if="roadmap.droppedUnsafeExerciseCount > 0" variant="info" class="text-xs">
              Rào chắn hậu kiểm an toàn đã tự động loại bỏ
              <strong>{{ roadmap.droppedUnsafeExerciseCount }}</strong> bài tập không hợp lệ hoặc chống chỉ định với hồ sơ của bạn.
            </UiAlert>
          </div>
        </UiCard>

        <!-- Workout Days -->
        <div class="space-y-3">
          <h3 class="flex items-center gap-2 text-sm font-bold text-slate-900">
            <Dumbbell class="h-4 w-4 text-emerald-600" aria-hidden="true" />
            <span>Gợi ý lịch tập theo ngày ({{ roadmap.payload.workoutDays.length }} buổi)</span>
          </h3>

          <UiCard v-if="roadmap.payload.workoutDays.length === 0">
            <p class="text-sm text-slate-600">
              Chưa có bài tập khả dụng sau khi lọc theo chấn thương và trạng thái thiết bị. Vui lòng trao đổi trực tiếp với PT để được thiết kế buổi tập an toàn.
            </p>
          </UiCard>

          <UiCard
            v-for="day in roadmap.payload.workoutDays"
            :key="day.dayIndex"
          >
            <template #header>
              <div class="flex flex-wrap items-center justify-between gap-2">
                <h4 class="text-sm font-bold text-slate-900">
                  Ngày {{ day.dayIndex }} — {{ day.focus }}
                </h4>
                <UiBadge variant="outline">{{ day.exercises.length }} bài</UiBadge>
              </div>
            </template>

            <ul class="divide-y divide-slate-100">
              <li
                v-for="ex in day.exercises"
                :key="`${day.dayIndex}-${ex.exerciseId}`"
                class="space-y-1 py-2.5 first:pt-0 last:pb-0"
              >
                <div class="flex flex-wrap items-center justify-between gap-2">
                  <span class="text-sm font-semibold text-slate-900">{{ ex.exerciseName }}</span>
                  <UiBadge variant="secondary">{{ ex.primaryMuscleLabel }}</UiBadge>
                </div>
                <p class="text-xs text-slate-600">
                  <strong>{{ ex.sets }} hiệp × {{ ex.reps }} reps</strong> · Nghỉ {{ ex.restSeconds }} giây
                </p>
                <p v-if="ex.note" class="text-xs text-slate-500">{{ ex.note }}</p>
              </li>
            </ul>
          </UiCard>
        </div>

        <!-- Meal Suggestions -->
        <UiCard>
          <template #header>
            <h3 class="flex items-center gap-2 text-sm font-bold text-slate-900">
              <Utensils class="h-4 w-4 text-emerald-600" aria-hidden="true" />
              <span>Gợi ý thực đơn trong ngày ({{ roadmap.payload.mealSuggestions.length }} món)</span>
            </h3>
          </template>

          <p v-if="roadmap.payload.mealSuggestions.length === 0" class="text-sm text-slate-500">
            Chưa có gợi ý món ăn trong lộ trình này.
          </p>

          <ul v-else class="divide-y divide-slate-100">
            <li
              v-for="(meal, idx) in roadmap.payload.mealSuggestions"
              :key="`${meal.mealType}-${meal.foodId}-${idx}`"
              class="space-y-1 py-2.5 first:pt-0 last:pb-0"
            >
              <div class="flex flex-wrap items-center gap-2">
                <UiBadge :variant="meal.mealType === 'Snack' ? 'warning' : 'secondary'">
                  {{ meal.mealTypeLabel }}
                </UiBadge>
                <span class="text-sm font-semibold text-slate-900">{{ meal.foodName }}</span>
              </div>
              <p class="text-xs text-slate-600">
                Khẩu phần: <strong>{{ formatDecimal(meal.servings) }} × {{ meal.servingUnit }}</strong>
              </p>
              <p v-if="meal.note" class="text-xs text-slate-500">{{ meal.note }}</p>
            </li>
          </ul>
        </UiCard>
      </template>
    </div>

    <!-- TAB 3: TRỢ LÝ AI (REQ-33, REQ-34 · BR-36, BR-37, BR-38) -->
    <div v-else class="space-y-4">
      <!-- Permanent fixed compliance header (BR-37) -->
      <div
        class="space-y-2.5 rounded-2xl border border-amber-300 bg-amber-50 p-4 text-sm text-amber-950"
        role="note"
        aria-label="Thông báo tuân thủ AI và miễn trừ trách nhiệm y khoa"
      >
        <div class="flex flex-wrap items-center justify-between gap-2">
          <div class="flex flex-wrap items-center gap-2">
            <UiBadge variant="warning">
              <Bot class="h-3.5 w-3.5" aria-hidden="true" />
              <span>Trợ lý AI tự động</span>
            </UiBadge>
            <span class="text-xs font-bold uppercase tracking-wide text-amber-900">
              Miễn trừ trách nhiệm y khoa
            </span>
          </div>
          <UiBadge :variant="isPublicChatTier ? 'secondary' : 'success'">
            <Lock v-if="isPublicChatTier" class="h-3 w-3" aria-hidden="true" />
            <span>{{ chatTierLabel }}</span>
          </UiBadge>
        </div>

        <p class="text-xs leading-relaxed text-amber-900">
          {{ chatDisclosureVi }}
          {{ chatDisclaimerVi }}
        </p>
        <p class="text-xs leading-relaxed text-amber-900">
          {{ chatEscalationHintVi }}
        </p>

        <div class="flex flex-wrap items-center gap-2 pt-1">
          <UiButton
            as-child
            variant="outline"
            size="sm"
            class="border-amber-400 bg-white text-amber-950 hover:bg-amber-100"
          >
            <RouterLink to="/member/chat">
              <UserCheck class="h-4 w-4 text-amber-800" aria-hidden="true" />
              <span>Chuyển sang PT / Hỗ trợ con người</span>
            </RouterLink>
          </UiButton>

          <RouterLink
            v-if="isPublicChatTier"
            to="/member/plans"
            class="inline-flex min-h-9 items-center rounded-lg px-2 text-xs font-semibold text-emerald-800 underline underline-offset-2 hover:text-emerald-900"
          >
            Xem / gia hạn gói để mở khóa kho đầy đủ
          </RouterLink>
        </div>
      </div>

      <UiAlert v-if="chatError" variant="destructive" title="Thông báo trợ lý AI">
        {{ chatError }}
      </UiAlert>

      <UiCard>
        <template #header>
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 class="text-base font-bold text-slate-900">Hỏi đáp trợ lý AI Smart Fitness</h2>
              <p class="mt-0.5 text-xs text-slate-500">
                Phân quyền tri thức theo trạng thái gói · Không gửi thông tin cá nhân (0% PII).
              </p>
            </div>
            <UiButton
              variant="outline"
              size="icon"
              aria-label="Tải lại lịch sử trò chuyện"
              :disabled="isLoadingChat || isSendingChat"
              @click="loadChatHistory"
            >
              <RefreshCw
                :class="['h-4 w-4', isLoadingChat ? 'animate-spin' : '']"
                aria-hidden="true"
              />
            </UiButton>
          </div>
        </template>

        <!-- Message List -->
        <div
          ref="chatScrollRef"
          class="max-h-[28rem] min-h-[16rem] space-y-3 overflow-y-auto rounded-xl border border-slate-200 bg-slate-50/70 p-3"
          aria-live="polite"
        >
          <div v-if="chatHasMore" class="flex justify-center pb-1">
            <UiButton
              variant="outline"
              size="sm"
              class="min-h-10 bg-white"
              :disabled="isLoadingOlderChat"
              @click="loadOlderChatMessages"
            >
              <Loader2
                v-if="isLoadingOlderChat"
                class="h-3.5 w-3.5 animate-spin"
                aria-hidden="true"
              />
              <span>Tải thêm 20 tin cũ hơn</span>
            </UiButton>
          </div>

          <div
            v-if="isLoadingChat && chatMessages.length === 0"
            class="flex items-center justify-center gap-2 py-12 text-sm text-slate-500"
          >
            <Loader2 class="h-5 w-5 animate-spin text-emerald-600" aria-hidden="true" />
            <span>Đang tải lịch sử hội thoại...</span>
          </div>

          <div
            v-else-if="chatMessages.length === 0"
            class="space-y-3 py-8 text-center"
          >
            <Bot class="mx-auto h-8 w-8 text-slate-400" aria-hidden="true" />
            <div class="space-y-1">
              <p class="text-sm font-semibold text-slate-800">Bắt đầu đặt câu hỏi cho trợ lý AI</p>
              <p class="mx-auto max-w-sm text-xs leading-relaxed text-slate-500">
                Hỏi về giờ mở cửa, cách thanh toán, cài đặt PWA{{
                  isPublicChatTier ? '.' : ', quy định hủy lịch PT, bảo lưu hoặc chuỗi Streak.'
                }}
              </p>
            </div>
            <div class="flex flex-wrap justify-center gap-2 pt-1">
              <button
                v-for="suggestion in CHAT_SUGGESTIONS"
                :key="suggestion"
                type="button"
                class="min-h-9 cursor-pointer rounded-full border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 transition-colors hover:border-emerald-500 hover:bg-emerald-50 hover:text-emerald-800"
                :disabled="isSendingChat"
                @click="handleSendChat(suggestion)"
              >
                {{ suggestion }}
              </button>
            </div>
          </div>

          <div
            v-for="msg in chatMessages"
            :key="msg.id"
            :class="[
              'flex flex-col gap-1',
              msg.sender === 'User' ? 'items-end' : 'items-start',
            ]"
          >
            <div
              :class="[
                'max-w-[88%] space-y-2 rounded-2xl px-3.5 py-2.5 text-sm leading-relaxed whitespace-pre-wrap sm:max-w-[80%]',
                msg.sender === 'User'
                  ? 'rounded-br-sm bg-emerald-600 text-white'
                  : 'rounded-bl-sm border border-slate-200 bg-white text-slate-800 shadow-xs',
              ]"
            >
              <div
                v-if="msg.sender === 'Assistant' && (msg.isFallback || msg.isMedicalRefusal)"
                class="flex flex-wrap items-center gap-1.5"
              >
                <UiBadge v-if="msg.isMedicalRefusal" variant="destructive">
                  <ShieldAlert class="h-3 w-3" aria-hidden="true" />
                  <span>Từ chối y khoa</span>
                </UiBadge>
                <UiBadge v-else-if="msg.isFallback" variant="warning">
                  <span>Dự phòng nội bộ</span>
                </UiBadge>
              </div>

              <p>{{ msg.content }}</p>

              <div
                v-if="msg.sender === 'Assistant' && getMatchedDocTitles(msg.id).length > 0"
                class="flex flex-wrap items-center gap-1 border-t border-slate-100 pt-2"
              >
                <span class="text-[11px] font-medium text-slate-500">Nguồn:</span>
                <span
                  v-for="title in getMatchedDocTitles(msg.id)"
                  :key="`${msg.id}-${title}`"
                  class="rounded-md bg-slate-100 px-2 py-0.5 text-[11px] font-medium text-slate-700"
                >
                  {{ title }}
                </span>
              </div>
            </div>

            <span class="px-1 text-[11px] text-slate-400">
              {{ formatTimeVi(msg.createdAt) }}
            </span>
          </div>

          <div v-if="isSendingChat" class="flex items-start">
            <div class="inline-flex items-center gap-2 rounded-2xl rounded-bl-sm border border-slate-200 bg-white px-3.5 py-2.5 text-xs text-slate-600 shadow-xs">
              <Loader2 class="h-3.5 w-3.5 animate-spin text-emerald-600" aria-hidden="true" />
              <span>Trợ lý AI đang trả lời...</span>
            </div>
          </div>
        </div>

        <!-- Composer -->
        <template #footer>
          <form class="flex items-center gap-2" @submit.prevent="handleSendChat()">
            <label for="ai-chat-input" class="sr-only">Nhập câu hỏi cho trợ lý AI</label>
            <input
              id="ai-chat-input"
              v-model="chatQuestion"
              type="text"
              maxlength="1000"
              placeholder="Nhập câu hỏi về phòng tập, gói tập, tập luyện..."
              class="min-h-12 flex-1 rounded-xl border border-slate-300 bg-white px-3.5 text-sm text-slate-900 placeholder:text-slate-400 focus:border-emerald-600 focus:outline-none focus:ring-2 focus:ring-emerald-600/20"
              :disabled="isSendingChat"
            />
            <UiButton
              type="submit"
              size="mobile"
              class="min-h-12 shrink-0 px-4"
              :disabled="isSendingChat || !chatQuestion.trim()"
            >
              <Loader2 v-if="isSendingChat" class="h-4 w-4 animate-spin" aria-hidden="true" />
              <Send v-else class="h-4 w-4" aria-hidden="true" />
              <span>Gửi</span>
            </UiButton>
          </form>
        </template>
      </UiCard>
    </div>
  </div>
</template>
